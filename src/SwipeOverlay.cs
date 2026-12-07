using static SpaceSwipe.Native;

namespace SpaceSwipe;

/// <summary>
/// 현재 데스크톱과 양옆 데스크톱을 DWM 실시간 썸네일(바탕화면 + 창)로 그려 두고, 가로로 밀어 보여 주는 오버레이.
/// 도구 창이라 모든 데스크톱에 보이고, 포커스를 가져가지 않는다. 작업 표시줄은 가리지 않도록 작업 영역만 덮는다.
/// </summary>
internal sealed class SwipeOverlay : Form
{
    private sealed record Thumb(IntPtr Id, int Page, Rectangle Rect);

    private readonly List<Thumb> _thumbs = new();
    private Rectangle _area;                 // 오버레이가 덮는 화면 영역 (작업 영역)

    public int PageWidth { get; private set; }
    public int Current { get; private set; } = -1;
    public bool HasLeft { get; private set; }
    public bool HasRight { get; private set; }
    public int ThumbCount => _thumbs.Count;

    private static readonly HashSet<string> ShellClasses = new(StringComparer.Ordinal) {
        "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Windows.UI.Core.CoreWindow",
    };

    public SwipeOverlay()
    {
        FormBorderStyle = FormBorderStyle.None;
        BackColor = Color.Black;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        _ = Handle;                          // 미리 만들어 두어 첫 제스처가 늦지 않게
    }

    protected override CreateParams CreateParams
    {
        get {
            var cp = base.CreateParams;
            cp.ExStyle |= (int)(WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST);
            return cp;
        }
    }

    protected override bool ShowWithoutActivation => true;

    /// <summary>숨긴 채로 썸네일을 준비한다 (세 손가락이 닿는 순간 호출).</summary>
    public bool Prepare()
    {
        Release();
        var screen = Screen.PrimaryScreen!;
        _area = screen.WorkingArea;
        PageWidth = screen.Bounds.Width;
        Bounds = _area;

        Current = VirtualDesktops.Current;
        int count = VirtualDesktops.Count;
        if (Current < 0 || count < 1)
            return false;
        HasLeft = Current > 0;
        HasRight = Current < count - 1;

        // EnumWindows는 위에서 아래 순서: 아래 창부터 등록해야 위 창이 위에 그려진다
        var windows = new List<(IntPtr Hwnd, int Page)>();
        EnumWindows((h, _) => {
            int page = PageOf(h);
            if (page != int.MinValue)
                windows.Add((h, page));
            return true;
        }, IntPtr.Zero);
        windows.Reverse();

        IntPtr progman = FindWindow("Progman", null);
        foreach (int page in new[] { -1, 0, 1 }) {
            if ((page == -1 && !HasLeft) || (page == 1 && !HasRight))
                continue;
            if (progman != IntPtr.Zero)
                Register(progman, page);                 // 바탕화면 (배경 + 아이콘)
            foreach (var w in windows)
                if (w.Page == page)
                    Register(w.Hwnd, page);
        }
        Log.Write($"prepared desktop {Current} (left={HasLeft} right={HasRight}) thumbs={_thumbs.Count}");
        return true;
    }

    private int PageOf(IntPtr h)
    {
        if (h == Handle || !IsWindowVisible(h) || IsIconic(h) || GetAncestor(h, GA_ROOT) != h)
            return int.MinValue;
        long ex = (long)GetWindowLongPtr(h, GWL_EXSTYLE);
        if ((ex & WS_EX_TOOLWINDOW) != 0 && (ex & WS_EX_APPWINDOW) == 0)
            return int.MinValue;                         // 도구 창은 모든 데스크톱에 떠 있음
        if (ShellClasses.Contains(ClassName(h)))
            return int.MinValue;
        int cloaked = Cloaked(h);
        if (cloaked == 0)
            return 0;                                    // 지금 보이는 데스크톱
        if ((cloaked & 2) == 0 || (cloaked & 1) != 0)    // 셸이 가린 것(다른 데스크톱)만. 앱이 스스로 가린 창은 제외
            return int.MinValue;
        int page = VirtualDesktops.WindowDesktop(h) - Current;
        return page is -1 or 1 ? page : int.MinValue;
    }

    private void Register(IntPtr source, int page)
    {
        if (DwmRegisterThumbnail(Handle, source, out IntPtr id) != 0)
            return;
        GetWindowRect(source, out var r);
        _thumbs.Add(new Thumb(id, page, new Rectangle(r.Left - _area.Left, r.Top - _area.Top, r.Width, r.Height)));
    }

    /// <summary>내용을 offset(px, 오른쪽 +)만큼 옮겨 그린다. 렌더 스레드에서 호출.</summary>
    public void Render(double offset)
    {
        int shift = (int)Math.Round(offset);
        foreach (var t in _thumbs) {
            int x = t.Rect.X + t.Page * PageWidth + shift;
            var p = new DWM_THUMBNAIL_PROPERTIES {
                dwFlags = DWM_TNP_RECTDESTINATION | DWM_TNP_VISIBLE | DWM_TNP_OPACITY,
                rcDestination = new RECT { Left = x, Top = t.Rect.Y, Right = x + t.Rect.Width, Bottom = t.Rect.Y + t.Rect.Height },
                opacity = 255,
                fVisible = x + t.Rect.Width > 0 && x < _area.Width ? 1 : 0,
            };
            DwmUpdateThumbnailProperties(t.Id, ref p);
        }
    }

    public void ShowOverlay()
    {
        Render(0);
        SetWindowPos(Handle, HWND_TOPMOST, _area.X, _area.Y, _area.Width, _area.Height, SWP_NOACTIVATE);
        ShowWindow(Handle, SW_SHOWNOACTIVATE);
        DwmFlush();
    }

    public void HideOverlay()
    {
        ShowWindow(Handle, SW_HIDE);
        Release();
    }

    public void Release()
    {
        foreach (var t in _thumbs)
            DwmUnregisterThumbnail(t.Id);
        _thumbs.Clear();
    }
}
