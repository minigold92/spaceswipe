using System.Diagnostics;
using static SpaceSwipe.Native;

namespace SpaceSwipe;

/// <summary>
/// 제스처 → 오버레이 → 실제 데스크톱 전환을 잇는다.
/// UI 스레드: 제스처 이벤트, 준비/전환. 렌더 스레드: 합성 주기(DwmFlush)마다 위치만 갱신.
/// 모든 데스크톱이 한 줄로 놓여 있고, 넘어가는 중에 다시 잡아 이어 밀 수 있다. 실제 전환은 손을 다 뗀 마지막에 한 번.
/// </summary>
internal sealed class SwipeController : IDisposable
{
    private const ushort VK_LWIN = 0x5B, VK_TAB = 0x09, VK_D = 0x44, VK_ESCAPE = 0x1B;
    private const double ViewTrustMs = 800;   // 작업 보기가 열리기까지 걸리는 시간 동안은 방금 보낸 동작의 결과를 믿는다
    private const double StallMs = 1000;      // 손가락 보고가 이만큼 끊기면 손을 뗀 것으로 본다
    private const double EdgeDwellMs = 600;   // 창을 끌어 화면 끝에 이만큼 머물면 옆 데스크톱으로 (맥과 같은 동작)

    private readonly Settings _settings;
    private readonly SwipeOverlay _overlay = new();
    private readonly SynchronizationContext _ui;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly object _gate = new();

    private double _tracking;             // 줄의 위치(px): 페이지 k가 tracking + k*폭에 보인다. UI 스레드가 쓰고 렌더 스레드가 읽음
    private Spring? _spring;
    private double _springStart;
    private int _target;                  // 놓았을 때 가기로 한 페이지
    private int _anchor;                  // 이번 밀기의 기준 페이지 (한 번 밀 때 여기서 한 칸까지)
    private double _x0;                   // 이번 밀기를 시작할 때의 줄 위치
    private Thread? _renderThread;
    private volatile bool _rendering;
    private bool _prepared, _shown, _busy;
    private bool _catching;               // 넘어가는 중에 손가락이 닿아 멈춰 잡은 상태 (아직 밀기 전)
    private double _lastDesktopCheck;
    private long _lastFrameCount;
    private double _lastFrameAt, _lastPadDx;
    private readonly System.Windows.Forms.Timer _watchdog = new() { Interval = 250 };
    private readonly System.Windows.Forms.Timer _edgeTimer = new() { Interval = 50 };
    private int _edgeDir;
    private double _edgeSince;
    private ShellView _view;
    // 최대화된 창을 끌면 Windows가 끌기 시작할 때 최대화를 푼다. 데려간 창이면 놓을 때 다시 최대화한다
    private readonly WinEventProc _winEvent;  // 네이티브 쪽이 들고 있으므로 수집되지 않게 붙잡아 둔다
    private readonly IntPtr _moveSizeHook;
    private IntPtr _dragWindow;
    private bool _dragWasMaximized, _dragCarried;
    private double _viewAt = double.NegativeInfinity;

    public GestureRecognizer Recognizer { get; } = new();

    /// <summary>좌우 전환이 끝났을 때 (전환 전 데스크톱, 전환 후 데스크톱).</summary>
    public event Action<int, int>? Finished;

    /// <summary>제스처 도중 SpaceSwipe가 아닌 쪽(대개 Windows 기본 세 손가락 제스처)이 데스크톱을 바꿈.</summary>
    public event Action? ExternalSwitch;

    public SwipeController(Settings settings)
    {
        _settings = settings;
        _ui = SynchronizationContext.Current ?? throw new InvalidOperationException("UI 스레드에서 만들어야 합니다");
        Recognizer.Armed += OnArmed;
        Recognizer.Disarmed += OnDisarmed;
        Recognizer.HorizontalBegin += OnBegin;
        Recognizer.HorizontalUpdate += OnUpdate;
        Recognizer.HorizontalEnd += OnEnd;
        Recognizer.Vertical += OnVertical;
        Recognizer.Pinch += OnPinch;
        _watchdog.Tick += (_, _) => CheckStalled();
        _edgeTimer.Tick += (_, _) => CheckEdgeDrag();
        _edgeTimer.Start();
        _winEvent = OnWinEvent;
        _moveSizeHook = SetWinEventHook(EVENT_SYSTEM_MOVESIZESTART, EVENT_SYSTEM_MOVESIZEEND, IntPtr.Zero, _winEvent, 0, 0, WINEVENT_OUTOFCONTEXT);
    }

    private void OnWinEvent(IntPtr hook, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (idObject != OBJID_WINDOW)
            return;
        IntPtr window = GetAncestor(hwnd, GA_ROOT);
        if (evt == EVENT_SYSTEM_MOVESIZESTART) {
            _dragWindow = window;
            _dragWasMaximized = IsZoomed(window);    // 끌기 시작 때는 아직 최대화 상태
            _dragCarried = false;
        } else if (evt == EVENT_SYSTEM_MOVESIZEEND && window == _dragWindow) {
            if (_dragCarried && _dragWasMaximized && !IsZoomed(window)) {
                ShowWindow(window, SW_MAXIMIZE);     // 최대화된 채 데려간 것: 새 데스크톱에서도 최대화로
                Log.Write("re-maximized carried window");
            }
            _dragWindow = IntPtr.Zero;
        }
    }

    private double Width => _overlay.PageWidth;
    private double Now => _clock.Elapsed.TotalMilliseconds;
    private int Nearest(double x) => SwipePhysics.NearestPage(x, Width, _overlay.MinPage, _overlay.MaxPage);

    private void OnArmed()
    {
        if (_shown && _rendering && TryCatch())
            return;
        if (_busy)
            return;
        double t = Now;
        _prepared = _overlay.Prepare(DraggedWindow());   // 창을 끄는 중이면 그 창을 데려간다
        Log.Write($"prepare {Now - t:F1}ms");
    }

    /// <summary>넘어가는 애니메이션 도중 손가락이 닿음: 그 자리에서 멈춰 잡는다 (맥처럼).</summary>
    private bool TryCatch()
    {
        lock (_gate) {
            if (_spring == null)
                return false;
            _tracking = _spring.Position(_clock.Elapsed.TotalSeconds - _springStart);
            _spring = null;
        }
        _catching = true;
        _lastFrameCount = Recognizer.FrameCount;
        _lastFrameAt = Now;
        Log.Write($"caught at page {-_tracking / Width:F2}");
        return true;
    }

    private void OnDisarmed()
    {
        if (_catching) {                      // 잡기만 하고 밀지 않음 (톡 치기, 위아래, 오므리기): 가까운 페이지로
            _catching = false;
            Settle();
            return;
        }
        if (!_busy && _prepared && !_shown) {
            _overlay.Release();
            _prepared = false;
        }
    }

    private void OnBegin()
    {
        if (_catching) {                      // 잡은 곳에서 이어 밀기
            _catching = false;
            _anchor = Nearest(_tracking);
            _x0 = _tracking;
            return;
        }
        if (_busy || !_prepared)
            return;
        _busy = _shown = true;
        _anchor = 0;
        _x0 = 0;
        lock (_gate) {
            _tracking = 0;
            _spring = null;
        }
        double t = Now;
        _overlay.ShowOverlay();
        Log.Write($"begin (show {Now - t:F1}ms)");
        StartRender();
    }

    private void StartRender()
    {
        _rendering = true;
        _renderThread = new Thread(RenderLoop) { IsBackground = true, Priority = ThreadPriority.AboveNormal, Name = "SpaceSwipe.Render" };
        _renderThread.Start();
        _lastFrameCount = Recognizer.FrameCount;
        _lastFrameAt = Now;
        _watchdog.Start();
    }

    private double ToScreen(double padDx) =>
        SwipePhysics.Track(_x0 + padDx * _settings.Gain * Width, Width, _overlay.MinPage, _overlay.MaxPage);

    private void OnUpdate(double padDx)
    {
        if (!_shown || _catching)
            return;
        lock (_gate)
            _tracking = ToScreen(padDx);
        _lastPadDx = padDx;
        // 0.1초마다: 오버레이 뒤에서 데스크톱이 바뀌었으면 화면이 엉키기 전에 걷는다
        double now = Now;
        if (now - _lastDesktopCheck > 100) {
            _lastDesktopCheck = now;
            if (VirtualDesktops.Current != _overlay.Current)
                Abort();
        }
    }

    /// <summary>
    /// 손가락이 닿아 있는데 보고가 끊김 (보고 누락, 제스처 도중 끄기, 잠금/절전 등).
    /// 그대로 두면 오버레이가 작업 영역을 덮은 채 클릭을 막으므로, 그 자리에서 놓은 것으로 끝낸다.
    /// </summary>
    private void CheckStalled()
    {
        if (!_shown)
            return;
        double now = Now;
        bool animating;
        lock (_gate)
            animating = _spring != null;
        if (animating || Recognizer.FrameCount != _lastFrameCount) {
            _lastFrameCount = Recognizer.FrameCount;
            _lastFrameAt = now;
            return;
        }
        if (now - _lastFrameAt < StallMs)
            return;
        Log.Error("touch reports stopped mid-swipe; ending it");
        Recognizer.Cancel();
        if (_catching) {
            _catching = false;
            Settle();
        } else
            OnEnd(_lastPadDx, 0);
    }

    private void Teardown()
    {
        _watchdog.Stop();
        _rendering = false;
        _renderThread?.Join(200);
        _overlay.HideOverlay();
        _shown = _prepared = _busy = _catching = false;
    }

    /// <summary>예상 못 한 오류 뒤: 진행 중인 제스처를 버리고 화면을 원래대로.</summary>
    public void Recover()
    {
        Recognizer.Cancel();
        Teardown();
    }

    private void Abort()
    {
        int from = _overlay.Current;
        Teardown();
        Log.Write($"aborted: desktop changed outside SpaceSwipe ({from} -> {VirtualDesktops.Current})");
        ExternalSwitch?.Invoke();
        Finished?.Invoke(from, VirtualDesktops.Current);
    }

    private void OnEnd(double padDx, double padVelocity)
    {
        if (!_shown || _catching)
            return;
        double x = ToScreen(padDx);
        var (target, velocity) = SwipePhysics.Release(x, padVelocity * _settings.Gain * Width, Width,
            _anchor, _overlay.MinPage, _overlay.MaxPage);
        StartSpring(x, target, velocity);
        Log.Write($"end dx={padDx:F3} v={padVelocity:F2} x={x:F0} anchor={_anchor} -> page {target}");
    }

    /// <summary>잡았다가 밀지 않고 놓음: 지금 가장 많이 보이는 페이지로.</summary>
    private void Settle()
    {
        double x;
        lock (_gate)
            x = _tracking;
        StartSpring(x, Nearest(x), 0);
    }

    private void StartSpring(double x, int target, double velocity)
    {
        _target = target;
        lock (_gate) {
            _spring = new Spring(x, -target * Width, velocity);
            _springStart = _clock.Elapsed.TotalSeconds;
        }
    }

    private void RenderLoop()
    {
        try {
            while (_rendering) {
                double x;
                bool done = false;
                lock (_gate) {
                    if (_spring != null) {
                        double t = _clock.Elapsed.TotalSeconds - _springStart;
                        x = _spring.Position(t);
                        if (_spring.IsDone(t)) {
                            x = _spring.Target;
                            done = true;
                        }
                    } else
                        x = _tracking;
                }
                _overlay.Render(x);
                DwmFlush();                       // 다음 화면 합성까지 대기 (120Hz면 약 8ms)
                if (done) {
                    _rendering = false;
                    _ui.Post(_ => Complete(), null);
                }
            }
        } catch (Exception e) {
            Log.Error("render failed: " + e);
            _rendering = false;
            _ui.Post(_ => Recover(), null);
        }
    }

    /// <summary>애니메이션이 끝난 뒤: 필요하면 실제 데스크톱을 바꾸고 오버레이를 걷는다.</summary>
    private void Complete()
    {
        if (!_shown)
            return;                           // 그 사이 Recover/Abort로 이미 정리됨
        _renderThread?.Join(200);
        int from = _overlay.Current, to = from + _target;
        if (VirtualDesktops.Current != from) {
            Abort();
            return;
        }
        bool carried = false;
        if (to != from) {
            _view = ShellView.Normal;         // 다른 데스크톱으로 가면 바탕 화면 보기 상태는 이어지지 않는다
            if (_overlay.Carried != IntPtr.Zero)
                carried = VirtualDesktops.MoveWindow(_overlay.Carried, to);   // 끌던 창도 함께
            if (carried && _overlay.Carried == _dragWindow)
                _dragCarried = true;
            VirtualDesktops.GoTo(to);
            var wait = Stopwatch.StartNew();
            while (VirtualDesktops.Current != to && wait.ElapsedMilliseconds < 300)
                Thread.Sleep(2);
            if (AnimationsEnabled())
                Thread.Sleep(450);            // Windows 전환 애니메이션이 오버레이 뒤에서 끝날 때까지
            DwmFlush();
            DwmFlush();                       // 새 데스크톱의 실제 창이 그려진 뒤에 오버레이를 걷음
        }
        Teardown();
        Log.Write($"finished {from} -> {VirtualDesktops.Current}{(carried ? " with dragged window" : "")}");
        Finished?.Invoke(from, VirtualDesktops.Current);
        if (Recognizer.IsArmed)
            OnArmed();                        // 애니메이션이 막 끝날 때 닿은 손가락: 다음 밀기를 바로 준비
    }

    private static bool AnimationsEnabled()
    {
        int on = 1;
        SystemParametersInfo(SPI_GETCLIENTAREAANIMATION, 0, ref on, 0);
        return on != 0;
    }

    /// <summary>
    /// 맥처럼 창을 끌어 화면 왼쪽/오른쪽 끝에 잠시 머물면 그 창을 데리고 옆 데스크톱으로.
    /// 계속 머물면 전환이 끝난 뒤 다시 머문 시간을 재어 한 칸씩 더 간다.
    /// </summary>
    private void CheckEdgeDrag()
    {
        if (!_settings.Enabled || _busy || (GetAsyncKeyState(VK_LBUTTON) & 0x8000) == 0) {
            _edgeDir = 0;
            return;
        }
        IntPtr window = DraggedWindow();
        GetCursorPos(out var p);
        var screen = SystemInformation.VirtualScreen;          // 모니터가 여러 대면 바깥쪽 끝만
        int dir = window == IntPtr.Zero ? 0 : p.X <= screen.Left ? -1 : p.X >= screen.Right - 1 ? 1 : 0;
        if (dir == 0) {
            _edgeDir = 0;
            return;
        }
        double now = Now;
        if (dir != _edgeDir) {
            _edgeDir = dir;
            _edgeSince = now;
            return;
        }
        if (now - _edgeSince < EdgeDwellMs)
            return;
        int target = VirtualDesktops.Current + dir;
        if (target < 0 || target >= VirtualDesktops.Count) {
            _edgeSince = double.PositiveInfinity;     // 그쪽엔 데스크톱이 없다: 끝에서 떨어졌다 다시 올 때까지 시도하지 않음
            return;
        }
        if (SwitchWithWindow(dir, window))
            _edgeDir = 0;
    }

    /// <summary>손가락 없이 옆 데스크톱으로 넘기는 애니메이션 (창을 끌어 화면 끝에 머물렀을 때).</summary>
    private bool SwitchWithWindow(int dir, IntPtr window)
    {
        if (_busy || !_overlay.Prepare(window))
            return false;
        if (dir < _overlay.MinPage || dir > _overlay.MaxPage) {
            _overlay.Release();               // 그쪽으로 더 갈 데스크톱이 없다
            return false;
        }
        _prepared = _busy = _shown = true;
        _anchor = 0;
        _x0 = 0;
        lock (_gate) {
            _tracking = 0;
            _spring = null;
        }
        _overlay.ShowOverlay();
        StartRender();
        StartSpring(0, dir, 0);
        Log.Write($"edge drag -> page {dir}");
        return true;
    }

    private void OnVertical(VerticalSwipe dir)
    {
        if (_busy)
            return;
        var (action, next) = ShellGestures.Next(CurrentView(), dir);
        Log.Write($"vertical {dir}: {action}");
        Perform(action, next);
    }

    private void OnPinch(PinchGesture g)
    {
        if (_busy)
            return;
        var (action, next) = ShellGestures.Next(CurrentView(), g);
        Log.Write($"pinch {g}: {action}");
        Perform(action, next);
    }

    private void Perform(ShellAction action, ShellView next)
    {
        switch (action) {
            case ShellAction.OpenTaskView: SendChord(VK_LWIN, VK_TAB); break;   // 맥의 Mission Control
            case ShellAction.CloseTaskView:
            case ShellAction.CloseStart: SendChord(VK_ESCAPE); break;           // 보던 창으로
            case ShellAction.ShowDesktop:
            case ShellAction.RestoreWindows: SendChord(VK_LWIN, VK_D); break;   // Win+D는 켜고 끄기
            case ShellAction.OpenStart: SendChord(VK_LWIN); break;              // 맥의 Launchpad
            default: return;
        }
        _view = next;
        _viewAt = Now;
    }

    /// <summary>
    /// 지금 작업 보기/바탕 화면/시작 메뉴 상태. 방금 제스처를 보냈으면 그 결과를, 아니면 포커스 창으로 판단한다
    /// (클릭으로 닫는 등 SpaceSwipe 밖에서 바뀐 것을 따라가기 위해).
    /// 바탕 화면은 SpaceSwipe가 Win+D로 보여 준 경우만 인정: 그냥 바탕 화면을 클릭한 상태에서 Win+D를 보내면 창이 모두 숨어 버린다.
    /// </summary>
    private ShellView CurrentView()
    {
        if (Now - _viewAt < ViewTrustMs)
            return _view;
        string cls = ClassName(GetForegroundWindow()), process = ForegroundProcessName();
        var view = cls == "XamlExplorerHostIslandWindow" ? ShellView.TaskView
            : process is "SearchHost" or "StartMenuExperienceHost" ? ShellView.Launchpad   // 25H2의 시작 메뉴는 SearchHost가 띄운다 (실측)
            : _view == ShellView.Desktop && cls is "Progman" or "WorkerW" ? ShellView.Desktop
            : ShellView.Normal;
        Log.Write($"view: foreground {cls}/{process} -> {view}");
        return view;
    }

    public void Dispose()
    {
        _watchdog.Dispose();
        _edgeTimer.Dispose();
        UnhookWinEvent(_moveSizeHook);
        _rendering = false;
        _renderThread?.Join(200);
        _overlay.Release();
        _overlay.Dispose();
    }
}
