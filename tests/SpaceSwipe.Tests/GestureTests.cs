using SpaceSwipe;

namespace SpaceSwipe.Tests;

public class GestureRecognizerTests
{
    private sealed class Recorder
    {
        public readonly List<string> Events = new();
        public double LastDx, EndDx, EndVelocity;
        public double? FirstDx;

        public Recorder(GestureRecognizer r)
        {
            r.Armed += () => Events.Add("armed");
            r.Disarmed += () => Events.Add("disarmed");
            r.HorizontalBegin += () => Events.Add("begin");
            r.HorizontalUpdate += dx => { FirstDx ??= dx; LastDx = dx; };
            r.HorizontalEnd += (dx, v) => { Events.Add("end"); EndDx = dx; EndVelocity = v; };
            r.Vertical += v => Events.Add("vertical:" + v);
        }
    }

    private static TouchFrame Frame(double t, int fingers, double dx, double dy = 0, bool tip = true, int idOffset = 0) =>
        new(Enumerable.Range(0, fingers).Select(k => new Contact(k + 1 + idOffset, 0.4 + 0.1 * k + dx, 0.5 + dy, tip)).ToArray(), t);

    private static void Swipe(GestureRecognizer r, int fingers, double totalDx, double totalDy, int steps, double stepMs)
    {
        r.OnFrame(Frame(0, fingers, 0));
        for (int s = 1; s <= steps; s++)
            r.OnFrame(Frame(s * stepMs, fingers, totalDx * s / steps, totalDy * s / steps));
        r.OnFrame(Frame((steps + 1) * stepMs, fingers, totalDx, totalDy, tip: false));
        r.OnFrame(new TouchFrame(Array.Empty<Contact>(), (steps + 2) * stepMs));
    }

    [Fact]
    public void Three_finger_horizontal_swipe_tracks_the_fingers_and_reports_velocity()
    {
        var r = new GestureRecognizer();
        var rec = new Recorder(r);
        Swipe(r, 3, -0.3, 0, steps: 30, stepMs: 8);
        Assert.Equal(new[] { "armed", "begin", "end" }, rec.Events);
        Assert.Equal(0, rec.FirstDx);                     // 시작 순간 화면이 튀지 않음
        Assert.Equal(-0.28, rec.EndDx, 3);                // 방향이 정해질 때까지의 0.02는 빼고 셈
        // 0.3 / (30 * 8ms) = 1.25 /s, 마지막 80ms 기준 같은 속도
        Assert.Equal(-1.25, rec.EndVelocity, 1);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public void Other_finger_counts_are_ignored(int fingers)
    {
        var r = new GestureRecognizer();
        var rec = new Recorder(r);
        Swipe(r, fingers, -0.3, 0, steps: 30, stepMs: 8);
        Assert.Empty(rec.Events);
    }

    [Fact]
    public void Adding_a_fourth_finger_before_moving_cancels_and_waits_for_lift()
    {
        var r = new GestureRecognizer();
        var rec = new Recorder(r);
        r.OnFrame(Frame(0, 3, 0));
        r.OnFrame(Frame(8, 4, 0));                       // 네 번째 손가락
        for (int s = 1; s <= 20; s++)
            r.OnFrame(Frame(8 + s * 8, 3, -0.02 * s));   // 다시 셋이 되어도 이 터치에서는 시작하지 않음
        Assert.Equal(new[] { "armed", "disarmed" }, rec.Events);
        r.OnFrame(new TouchFrame(Array.Empty<Contact>(), 400));
        Swipe(r, 3, 0.3, 0, steps: 20, stepMs: 8);       // 손을 뗀 뒤 새 제스처는 정상 동작
        Assert.Contains("begin", rec.Events);
    }

    [Theory]
    [InlineData(-0.12, "vertical:Up")]
    [InlineData(0.12, "vertical:Down")]
    [InlineData(0.18, "vertical:Down")]    // 길게 한 번 밀어도 한 번
    public void Vertical_swipe_fires_once(double dy, string expected)
    {
        var r = new GestureRecognizer();
        var rec = new Recorder(r);
        Swipe(r, 3, 0.01, dy, steps: 20, stepMs: 8);
        Assert.Equal(new[] { "armed", "disarmed", expected }, rec.Events);
    }

    [Fact]
    public void Up_then_down_in_one_touch_fires_both_and_going_further_down_fires_again()
    {
        var r = new GestureRecognizer();
        var rec = new Recorder(r);
        double t = 0;
        void At(double y) => r.OnFrame(Frame(t += 8, 3, 0, y));
        r.OnFrame(Frame(0, 3, 0));
        for (int s = 1; s <= 12; s++) At(-0.01 * s);          // 올림: 작업 보기
        for (int s = 1; s <= 12; s++) At(-0.12 + 0.01 * s);   // 내림: 보던 창으로
        for (int s = 1; s <= 20; s++) At(0.01 * s);           // 더 내림: 바탕 화면
        r.OnFrame(new TouchFrame(Array.Empty<Contact>(), t + 8));
        Assert.Equal(new[] { "armed", "disarmed", "vertical:Up", "vertical:Down", "vertical:Down" }, rec.Events);
    }

    [Fact]
    public void One_finger_lifting_early_does_not_jump_or_end_the_swipe()
    {
        var r = new GestureRecognizer();
        var rec = new Recorder(r);
        r.OnFrame(Frame(0, 3, 0));
        for (int s = 1; s <= 10; s++)
            r.OnFrame(Frame(s * 8, 3, -0.02 * s));
        // 3번 손가락이 먼저 떨어짐: 남은 두 손가락의 무게중심은 크게 달라지지만 이동량은 튀지 않아야 함
        for (int s = 11; s <= 20; s++)
            r.OnFrame(Frame(s * 8, 2, -0.02 * s));
        Assert.DoesNotContain("end", rec.Events);
        Assert.Equal(-0.38, rec.LastDx, 3);
        r.OnFrame(new TouchFrame(Array.Empty<Contact>(), 200));
        Assert.Contains("end", rec.Events);
    }

    [Fact]
    public void Small_jitter_does_not_start_a_gesture()
    {
        var r = new GestureRecognizer();
        var rec = new Recorder(r);
        Swipe(r, 3, 0.01, 0.005, steps: 10, stepMs: 8);
        Assert.Equal(new[] { "armed", "disarmed" }, rec.Events);   // 준비만 했다가, 손을 떼면 해제 (시작 안 함)
    }
}

public class SwipePhysicsTests
{
    private const double W = 2880;

    [Theory]
    [InlineData(-0.6 * W, 0, 1)]         // 반 넘게 끌면 넘어감 (오른쪽 데스크톱)
    [InlineData(0.6 * W, 0, -1)]         // 반대 방향 (왼쪽 데스크톱)
    [InlineData(-0.2 * W, 0, 0)]         // 조금만 끌고 멈추면 제자리
    [InlineData(-0.1 * W, -2.0 * W, 0)]  // 짧고 약하게 튕기면 제자리
    [InlineData(-0.36 * W, -4.4 * W, 1)] // 실제 기록의 빠른 넘김 (이동 0.18폭, 4.4W/s)은 넘어감
    [InlineData(-0.45 * W, 1.5 * W, 0)]  // 많이 끌었어도 되돌리며 놓으면 제자리
    public void Decides_like_a_mac(double offset, double velocity, int expected) =>
        Assert.Equal(expected, SwipePhysics.Decide(offset, velocity, W, hasLeft: true, hasRight: true));

    [Fact]
    public void Never_goes_past_the_first_or_last_desktop()
    {
        Assert.Equal(0, SwipePhysics.Decide(0.9 * W, 3 * W, W, hasLeft: false, hasRight: true));
        Assert.Equal(0, SwipePhysics.Decide(-0.9 * W, -3 * W, W, hasLeft: true, hasRight: false));
    }

    [Fact]
    public void Rubber_band_resists_more_the_further_it_is_pulled()
    {
        double a = SwipePhysics.RubberBand(0.2 * W, W), b = SwipePhysics.RubberBand(0.8 * W, W);
        Assert.True(a < 0.2 * W && b < 0.8 * W);
        Assert.True(b - a < 0.6 * W);
        Assert.True(SwipePhysics.RubberBand(-0.5 * W, W) < 0);
    }
}

public class SpringTests
{
    [Theory]
    [InlineData(-1000, -2880, -3000)]   // 넘어갈 때 (관성 이어받음)
    [InlineData(-600, 0, 500)]          // 제자리로 돌아올 때
    public void Settles_on_target_quickly_without_overshoot(double from, double to, double velocity)
    {
        var s = new Spring(from, to, velocity);
        double t = 0;
        double sign = Math.Sign(to - from);
        while (!s.IsDone(t)) {
            Assert.True(sign * (s.Position(t) - to) <= 0.5, $"overshoot at t={t:F3}: {s.Position(t):F1}");
            t += 1 / 120.0;
        }
        Assert.True(t < 0.4, $"took {t:F2}s");
        Assert.InRange(s.Position(t), to - 1.5, to + 1.5);
    }

    [Fact]
    public void Starts_from_the_release_position_and_velocity()
    {
        var s = new Spring(-700, -2880, -2500);
        Assert.Equal(-700, s.Position(0), 6);
        Assert.Equal(-2500, s.Velocity(0), 6);
    }
}

public class FrameAssemblerTests
{
    private static Contact C(int id) => new(id, 0.5, 0.5, true);

    [Fact]
    public void Parallel_report_with_all_fingers_is_one_frame()
    {
        var a = new FrameAssembler();
        var f = a.Add(3, new[] { C(1), C(2), C(3), C(0), C(0) }, 10);   // 5슬롯 중 3개만 유효
        Assert.NotNull(f);
        Assert.Equal(new[] { 1, 2, 3 }, f!.Contacts.Select(c => c.Id));
    }

    [Fact]
    public void Hybrid_reports_are_joined_until_the_reported_count()
    {
        var a = new FrameAssembler();
        Assert.Null(a.Add(3, new[] { C(1), C(2) }, 10));                 // 2슬롯 장치: 첫 보고서
        var f = a.Add(0, new[] { C(3), C(9) }, 11);                      // 이어지는 보고서 (count 0)
        Assert.NotNull(f);
        Assert.Equal(new[] { 1, 2, 3 }, f!.Contacts.Select(c => c.Id));
    }

    [Fact]
    public void Continuation_without_a_start_is_dropped_and_no_count_means_whole_report()
    {
        var a = new FrameAssembler();
        Assert.Null(a.Add(0, new[] { C(1) }, 10));
        var f = a.Add(-1, new[] { C(4), C(5) }, 11);
        Assert.Equal(2, f!.Contacts.Length);
    }
}

public class ShellGesturesTests
{
    [Theory]
    [InlineData(ShellView.Normal, VerticalSwipe.Up, ShellAction.OpenTaskView, ShellView.TaskView)]
    [InlineData(ShellView.Normal, VerticalSwipe.Down, ShellAction.ShowDesktop, ShellView.Desktop)]
    [InlineData(ShellView.TaskView, VerticalSwipe.Down, ShellAction.CloseTaskView, ShellView.Normal)]   // 올렸다 내리면 보던 창
    [InlineData(ShellView.TaskView, VerticalSwipe.Up, ShellAction.None, ShellView.TaskView)]
    [InlineData(ShellView.Desktop, VerticalSwipe.Up, ShellAction.RestoreWindows, ShellView.Normal)]   // 바탕 화면에서 올리면 창이 돌아옴
    [InlineData(ShellView.Desktop, VerticalSwipe.Down, ShellAction.None, ShellView.Desktop)]
    public void Vertical_swipe_follows_the_current_view(ShellView view, VerticalSwipe dir, ShellAction action, ShellView next) =>
        Assert.Equal((action, next), ShellGestures.Next(view, dir));
}
