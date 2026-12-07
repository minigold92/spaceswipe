using System.Diagnostics;
using static SpaceSwipe.Native;

namespace SpaceSwipe;

/// <summary>
/// 제스처 → 오버레이 → 실제 데스크톱 전환을 잇는다.
/// UI 스레드: 제스처 이벤트, 준비/전환. 렌더 스레드: 합성 주기(DwmFlush)마다 위치만 갱신.
/// </summary>
internal sealed class SwipeController : IDisposable
{
    private const ushort VK_LWIN = 0x5B, VK_TAB = 0x09, VK_D = 0x44;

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
        // 0.1초마다: 오버레이 뒤에서 데스크톱이 바뀌었으면 화면이 엉키기 전에 걷는다
        double now = _clock.Elapsed.TotalMilliseconds;
        if (now - _lastDesktopCheck > 100) {
            _lastDesktopCheck = now;
            if (VirtualDesktops.Current != _overlay.Current)
                Abort();
        }
    }

    private void Abort()
    {
        _rendering = false;
        _renderThread?.Join(200);
        int from = _overlay.Current;
        _overlay.HideOverlay();
        _shown = _prepared = _busy = false;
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
    }

    /// <summary>애니메이션이 끝난 뒤: 필요하면 실제 데스크톱을 바꾸고 오버레이를 걷는다.</summary>
    private void Complete()
    {
        _renderThread?.Join(200);
        int from = _overlay.Current, to = from;
        if (VirtualDesktops.Current != from) {
            Abort();
            return;
        }
        if (_decision != 0) {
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
        _overlay.HideOverlay();
        _shown = _prepared = _busy = false;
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
        Log.Write("vertical " + dir);
        if (dir == VerticalSwipe.Up)
            SendChord(VK_LWIN, VK_TAB);       // 작업 보기 (맥의 Mission Control)
        else
            SendChord(VK_LWIN, VK_D);         // 바탕 화면 보기
    }

    public void Dispose()
    {
        _rendering = false;
        _renderThread?.Join(200);
        _overlay.Release();
        _overlay.Dispose();
    }
}
