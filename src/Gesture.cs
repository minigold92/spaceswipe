namespace SpaceSwipe;

public enum VerticalSwipe { Up, Down }

/// <summary>
/// 세 손가락 제스처 인식 (UI·OS와 무관한 순수 로직).
/// - 세 손가락이 닿으면 Armed (썸네일 미리 준비용)
/// - 조금 움직이면 방향을 고정: 좌우면 손가락을 따라가는 추적, 위아래면 한 번만 발생
/// - 이동량은 손가락 ID별 변화량의 평균으로 구해, 손가락 하나가 먼저 떨어져도 튀지 않는다
/// </summary>
public sealed class GestureRecognizer
{
    public const int Fingers = 3;
    public double StartThreshold { get; set; } = 0.015;     // 터치패드 폭 대비, 방향 고정까지의 이동
    public double VerticalThreshold { get; set; } = 0.06;   // 위/아래로 인정할 이동 (방향을 바꿀 때도 이만큼)
    public double VerticalRepeatThreshold { get; set; } = 0.15; // 손을 떼지 않고 같은 방향으로 한 단계 더 갈 때
    public double VelocityWindowMs { get; set; } = 80;

    public event Action? Armed;                       // 세 손가락이 닿음
    public event Action? Disarmed;                    // 제스처 없이 끝남
    public event Action? HorizontalBegin;
    public event Action<double>? HorizontalUpdate;    // 누적 dx (터치패드 폭 단위, 오른쪽 +)
    public event Action<double, double>? HorizontalEnd; // 누적 dx, 속도 (폭/초)
    public event Action<VerticalSwipe>? Vertical;

    private enum State { Idle, Armed, Horizontal, VerticalPending, WaitLift }
    private State _state;
    private readonly Dictionary<int, (double X, double Y)> _last = new();
    private double _sumX, _sumY, _base;
    private int _lastVertical;                        // 이번 터치에서 마지막으로 낸 위(-1)/아래(+1), 아직 없으면 0
    private readonly List<(double T, double X)> _history = new();

    public bool IsTracking => _state == State.Horizontal;

    /// <summary>진행 중인 제스처를 버린다 (손을 뗀 보고가 끝내 오지 않았을 때). 다음 터치부터 새로 인식.</summary>
    public void Cancel() => _state = State.Idle;

    public void OnFrame(TouchFrame frame)
    {
        var tips = frame.Contacts.Where(c => c.Tip).ToArray();
        switch (_state) {
            case State.Idle:
                if (tips.Length == Fingers) {
                    _state = State.Armed;
                    _sumX = _sumY = 0;
                    _history.Clear();
                    Remember(tips);
                    Armed?.Invoke();
                }
                break;

            case State.Armed:
                if (tips.Length != Fingers) {     // 움직이기 전에 손가락 수가 바뀜: 이 터치는 무시
                    _state = tips.Length == 0 ? State.Idle : State.WaitLift;
                    Disarmed?.Invoke();
                    break;
                }
                Accumulate(tips);
                if (Math.Max(Math.Abs(_sumX), Math.Abs(_sumY)) < StartThreshold)
                    break;
                if (Math.Abs(_sumX) >= Math.Abs(_sumY)) {
                    _state = State.Horizontal;
                    _history.Add((frame.TimeMs, _sumX));
                    _base = _sumX;                // 방향이 정해질 때까지 움직인 만큼은 빼서, 화면이 0에서 시작하게 (툭 튀지 않게)
                    HorizontalBegin?.Invoke();
                    HorizontalUpdate?.Invoke(0);
                } else {
                    _state = State.VerticalPending;
                    _lastVertical = 0;
                    Disarmed?.Invoke();
                    CheckVertical();
                }
                break;

            case State.Horizontal:
                if (tips.Length < 2) {            // 손을 뗌 (하나쯤 먼저 떨어져도 계속 추적)
                    HorizontalEnd?.Invoke(_sumX - _base, Velocity());
                    _state = tips.Length == 0 ? State.Idle : State.WaitLift;
                    break;
                }
                Accumulate(tips);
                _history.Add((frame.TimeMs, _sumX));
                if (_history.Count > 64)
                    _history.RemoveRange(0, _history.Count - 64);
                HorizontalUpdate?.Invoke(_sumX - _base);
                break;

            case State.VerticalPending:
                if (tips.Length == 0) {
                    _state = State.Idle;
                    break;
                }
                Accumulate(tips);
                CheckVertical();
                break;

            case State.WaitLift:
                if (tips.Length == 0)
                    _state = State.Idle;
                break;
        }
    }

    /// <summary>
    /// 손을 떼기 전까지 여러 번 낼 수 있다: 올렸다 내리면 위 → 아래, 계속 더 내리면 아래 한 번 더.
    /// 같은 방향으로 한 단계 더 가려면 더 많이 움직여야 해서, 한 번 길게 민 것이 두 번으로 세어지지 않는다.
    /// </summary>
    private void CheckVertical()
    {
        int dir = Math.Sign(_sumY);
        double need = _lastVertical == 0 || dir != _lastVertical ? VerticalThreshold : VerticalRepeatThreshold;
        if (dir == 0 || Math.Abs(_sumY) < need)
            return;
        _lastVertical = dir;
        _sumY = 0;                                    // 다음 단계는 여기서부터 잰다
        Vertical?.Invoke(dir < 0 ? VerticalSwipe.Up : VerticalSwipe.Down);
    }

    private void Remember(Contact[] tips)
    {
        _last.Clear();
        foreach (var c in tips)
            _last[c.Id] = (c.X, c.Y);
    }

    private void Accumulate(Contact[] tips)
    {
        double dx = 0, dy = 0;
        int n = 0;
        foreach (var c in tips) {
            if (_last.TryGetValue(c.Id, out var p)) {
                dx += c.X - p.X;
                dy += c.Y - p.Y;
                n++;
            }
        }
        if (n > 0) {
            _sumX += dx / n;
            _sumY += dy / n;
        }
        Remember(tips);
    }

    private double Velocity()
    {
        if (_history.Count < 2)
            return 0;
        var last = _history[^1];
        var first = last;
        for (int i = _history.Count - 2; i >= 0; i--) {
            first = _history[i];
            if (last.T - first.T >= VelocityWindowMs)
                break;
        }
        double dt = (last.T - first.T) / 1000.0;
        return dt > 0 ? (last.X - first.X) / dt : 0;
    }
}

/// <summary>작업 보기 / 바탕 화면 보기 상태.</summary>
public enum ShellView { Normal, TaskView, Desktop }

public enum ShellAction { None, OpenTaskView, CloseTaskView, ShowDesktop, RestoreWindows }

/// <summary>
/// 위/아래 제스처를 지금 상태에 맞춰 해석 (Windows 기본 세 손가락 제스처와 같은 규칙):
/// 평소에 위 = 작업 보기, 아래 = 바탕 화면. 작업 보기에서 아래 = 닫고 보던 창으로. 바탕 화면에서 위 = 창 되돌리기.
/// </summary>
public static class ShellGestures
{
    public static (ShellAction Action, ShellView Next) Next(ShellView view, VerticalSwipe dir) => (view, dir) switch {
        (ShellView.Normal, VerticalSwipe.Up) => (ShellAction.OpenTaskView, ShellView.TaskView),
        (ShellView.Normal, VerticalSwipe.Down) => (ShellAction.ShowDesktop, ShellView.Desktop),
        (ShellView.TaskView, VerticalSwipe.Down) => (ShellAction.CloseTaskView, ShellView.Normal),
        (ShellView.Desktop, VerticalSwipe.Up) => (ShellAction.RestoreWindows, ShellView.Normal),
        _ => (ShellAction.None, view),
    };
}

/// <summary>놓았을 때 어디로 갈지 정하고, 끝까지 움직이는 계산.</summary>
public static class SwipePhysics
{
    /// <summary>화면 이동량(오른쪽 +)과 속도(px/s)로 결정. +1 = 오른쪽 데스크톱, -1 = 왼쪽, 0 = 제자리.</summary>
    public static int Decide(double offset, double velocity, double width, bool hasLeft, bool hasRight)
    {
        // 맥처럼 손가락을 따라 내용이 움직인다: 내용이 왼쪽(-)으로 가면 오른쪽 데스크톱이 드러남
        // 실제 기록: 의도한 빠른 넘김은 이동 0.36W 이상, 속도 4.4W/s 이상. 그보다 약한 건 반 넘게 끌었을 때만 넘긴다.
        double projected = offset + velocity * 0.06;              // 관성으로 조금 더 간 위치
        bool flickLeft = velocity < -3.0 * width && offset < -0.2 * width;
        bool flickRight = velocity > 3.0 * width && offset > 0.2 * width;
        if (hasRight && (projected <= -0.5 * width || flickLeft))
            return +1;
        if (hasLeft && (projected >= 0.5 * width || flickRight))
            return -1;
        return 0;
    }

    /// <summary>더 갈 데스크톱이 없을 때의 저항 (멀리 당길수록 덜 따라옴).</summary>
    public static double RubberBand(double offset, double width)
    {
        double d = Math.Abs(offset);
        return Math.Sign(offset) * width * (1 - 1 / (d * 0.55 / width + 1));
    }
}

/// <summary>임계 감쇠 스프링: 출렁임 없이 목표에 빠르게 붙는다. 시작 속도를 이어받아 관성이 자연스럽다.</summary>
public sealed class Spring
{
    private readonly double _a, _b;
    public double Target { get; }
    public double Omega { get; }

    public Spring(double from, double to, double velocity, double omega = 26)
    {
        Target = to;
        Omega = omega;
        _a = from - to;
        _b = velocity + omega * _a;
    }

    public double Position(double t) => Target + (_a + _b * t) * Math.Exp(-Omega * t);
    public double Velocity(double t) => (_b - Omega * (_a + _b * t)) * Math.Exp(-Omega * t);
    /// <summary>1.5px 안으로 들어오면 끝 (그 아래 꼬리는 눈에 보이지 않고 다음 제스처만 막는다. 끝나면 목표 위치로 붙인다).</summary>
    public bool IsDone(double t) => (Math.Abs(Position(t) - Target) < 1.5 && Math.Abs(Velocity(t)) < 60) || t > 1.0;
}
