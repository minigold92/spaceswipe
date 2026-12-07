using System.Diagnostics;
using static SpaceSwipe.Native;

namespace SpaceSwipe;

/// <summary>
/// 제스처 → 오버레이 → 실제 데스크톱 전환을 잇는다.
/// UI 스레드: 제스처 이벤트, 준비/전환. 렌더 스레드: 합성 주기(DwmFlush)마다 위치만 갱신.
/// </summary>
internal sealed class SwipeController : IDisposable
{
    private const ushort VK_LWIN = 0x5B, VK_TAB = 0x09, VK_D = 0x44, VK_ESCAPE = 0x1B;
    private const double ViewTrustMs = 800;   // 작업 보기가 열리기까지 걸리는 시간 동안은 방금 보낸 동작의 결과를 믿는다

    private readonly Settings _settings;
    private readonly SwipeOverlay _overlay = new();
    private readonly SynchronizationContext _ui;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly object _gate = new();

    private double _tracking;             // 손가락을 따라가는 위치(px), UI 스레드가 쓰고 렌더 스레드가 읽음
    private Spring? _spring;
    private double _springStart;
    private int _decision;
    private Thread? _renderThread;
    private volatile bool _rendering;
    private bool _prepared, _shown, _busy;
    private double _lastDesktopCheck;
    private double _lastFrameAt, _lastPadDx;
    private const double StallMs = 1000;      // 손가락 보고가 이만큼 끊기면 손을 뗀 것으로 본다
    private readonly System.Windows.Forms.Timer _watchdog = new() { Interval = 250 };
    private ShellView _view;
    private double _viewAt = double.NegativeInfinity;

    public GestureRecognizer Recognizer { get; } = new();

    /// <summary>한 번의 좌우 제스처가 끝났을 때 (전환 전 데스크톱, 전환 후 데스크톱).</summary>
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
        _watchdog.Tick += (_, _) => CheckStalled();
    }

    private double Width => _overlay.PageWidth;

    private void OnArmed()
    {
        if (_busy)
            return;
        double t = _clock.Elapsed.TotalMilliseconds;
        _prepared = _overlay.Prepare();
        Log.Write($"prepare {_clock.Elapsed.TotalMilliseconds - t:F1}ms");
    }

    private void OnDisarmed()
    {
        if (!_busy && _prepared && !_shown) {
            _overlay.Release();
            _prepared = false;
        }
    }

    private void OnBegin()
    {
        if (_busy || !_prepared)
            return;
        _busy = _shown = true;
        lock (_gate) {
            _tracking = 0;
            _spring = null;
        }
        double t = _clock.Elapsed.TotalMilliseconds;
        _overlay.ShowOverlay();
        Log.Write($"begin (show {_clock.Elapsed.TotalMilliseconds - t:F1}ms)");
        _rendering = true;
        _renderThread = new Thread(RenderLoop) { IsBackground = true, Priority = ThreadPriority.AboveNormal, Name = "SpaceSwipe.Render" };
        _renderThread.Start();
        _lastFrameAt = _clock.Elapsed.TotalMilliseconds;
        _lastPadDx = 0;
        _watchdog.Start();
    }

    private double ToScreen(double padDx)
    {
        double raw = padDx * _settings.Gain * Width;
        bool blocked = (raw > 0 && !_overlay.HasLeft) || (raw < 0 && !_overlay.HasRight);
        return blocked ? SwipePhysics.RubberBand(raw, Width) : raw;
    }

    private void OnUpdate(double padDx)
    {
        if (!_shown)
            return;
        lock (_gate)
            _tracking = ToScreen(padDx);
        double now = _clock.Elapsed.TotalMilliseconds;
        _lastFrameAt = now;
        _lastPadDx = padDx;
        // 0.1초마다: 오버레이 뒤에서 데스크톱이 바뀌었으면 화면이 엉키기 전에 걷는다
        if (now - _lastDesktopCheck > 100) {
            _lastDesktopCheck = now;
            if (VirtualDesktops.Current != _overlay.Current)
                Abort();
        }
    }

    /// <summary>
    /// 손을 뗀 보고가 끝내 오지 않음 (보고 누락, 제스처 도중 끄기, 잠금/절전 등).
    /// 그대로 두면 오버레이가 작업 영역을 덮은 채 클릭을 막으므로, 마지막 위치에서 놓은 것으로 끝낸다.
    /// </summary>
    private void CheckStalled()
    {
        if (!_shown || _spring != null || _clock.Elapsed.TotalMilliseconds - _lastFrameAt < StallMs)
            return;
        Log.Error("touch reports stopped mid-swipe; ending it");
        Recognizer.Cancel();
        OnEnd(_lastPadDx, 0);
    }

    private void Teardown()
    {
        _watchdog.Stop();
        _rendering = false;
        _renderThread?.Join(200);
        _overlay.HideOverlay();
        _shown = _prepared = _busy = false;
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
        if (!_shown)
            return;
        double offset = ToScreen(padDx);
        double velocity = padVelocity * _settings.Gain * Width;
        bool blocked = (offset > 0 && !_overlay.HasLeft) || (offset < 0 && !_overlay.HasRight);
        if (blocked)
            velocity *= 0.3;
        _decision = SwipePhysics.Decide(offset, velocity, Width, _overlay.HasLeft, _overlay.HasRight);
        lock (_gate) {
            _spring = new Spring(offset, -_decision * Width, velocity);
            _springStart = _clock.Elapsed.TotalSeconds;
        }
        Log.Write($"end dx={padDx:F3} v={padVelocity:F2} offset={offset:F0} -> decision {_decision}");
    }

    private void RenderLoop()
    {
        try {
            while (_rendering) {
                double offset;
                bool done = false;
                lock (_gate) {
                    if (_spring != null) {
                        double t = _clock.Elapsed.TotalSeconds - _springStart;
                        offset = _spring.Position(t);
                        if (_spring.IsDone(t)) {
                            offset = _spring.Target;
                            done = true;
                        }
                    } else
                        offset = _tracking;
                }
                _overlay.Render(offset);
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
        int from = _overlay.Current, to = from;
        if (VirtualDesktops.Current != from) {
            Abort();
            return;
        }
        if (_decision != 0) {
            _view = ShellView.Normal;         // 다른 데스크톱으로 가면 바탕 화면 보기 상태는 이어지지 않는다
            to = from + _decision;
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
        Log.Write($"finished {from} -> {VirtualDesktops.Current}");
        Finished?.Invoke(from, VirtualDesktops.Current);
    }

    private static bool AnimationsEnabled()
    {
        int on = 1;
        SystemParametersInfo(SPI_GETCLIENTAREAANIMATION, 0, ref on, 0);
        return on != 0;
    }

    private void OnVertical(VerticalSwipe dir)
    {
        if (_busy)
            return;
        var (action, next) = ShellGestures.Next(CurrentView(), dir);
        Log.Write($"vertical {dir}: {action}");
        switch (action) {
            case ShellAction.OpenTaskView: SendChord(VK_LWIN, VK_TAB); break;   // 맥의 Mission Control
            case ShellAction.CloseTaskView: SendChord(VK_ESCAPE); break;        // 보던 창으로
            case ShellAction.ShowDesktop:
            case ShellAction.RestoreWindows: SendChord(VK_LWIN, VK_D); break;   // Win+D는 켜고 끄기
            default: return;
        }
        _view = next;
        _viewAt = _clock.Elapsed.TotalMilliseconds;
    }

    /// <summary>
    /// 지금 작업 보기/바탕 화면 상태. 방금 제스처를 보냈으면 그 결과를, 아니면 포커스 창으로 판단한다
    /// (작업 보기를 클릭으로 닫는 등 SpaceSwipe 밖에서 바뀐 것을 따라가기 위해).
    /// 바탕 화면은 SpaceSwipe가 Win+D로 보여 준 경우만 인정: 그냥 바탕 화면을 클릭한 상태에서 위로 밀어 Win+D를 보내면 창이 모두 숨어 버린다.
    /// </summary>
    private ShellView CurrentView()
    {
        if (_clock.Elapsed.TotalMilliseconds - _viewAt < ViewTrustMs)
            return _view;
        string cls = ClassName(GetForegroundWindow());
        if (cls == "XamlExplorerHostIslandWindow")
            return ShellView.TaskView;
        if (_view == ShellView.Desktop && cls is "Progman" or "WorkerW")
            return ShellView.Desktop;
        return ShellView.Normal;
    }

    public void Dispose()
    {
        _watchdog.Dispose();
        _rendering = false;
        _renderThread?.Join(200);
        _overlay.Release();
        _overlay.Dispose();
    }
}
