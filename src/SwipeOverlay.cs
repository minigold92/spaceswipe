using static SpaceSwipe.Native;

namespace SpaceSwipe;

/// <summary>
/// 모든 데스크톱을 DWM 실시간 썸네일(바탕화면 + 창)로 한 줄로 그려 두고, 가로로 밀어 보여 주는 오버레이.
/// 넘어가는 중에 다시 잡아 여러 칸을 이어 갈 수 있도록 양옆 한 장이 아니라 전부 준비한다.
/// 도구 창이라 모든 데스크톱에 보이고, 포커스를 가져가지 않는다. 작업 표시줄은 가리지 않도록 작업 영역만 덮는다.
/// </summary>
internal sealed class SwipeOverlay : Form
{
    private sealed record Thumb(IntPtr Id, int Page, Rectangle Rect);

    private readonly List<Thumb> _thumbs = new();
    private Rectangle _area;                 // 오버레이가 덮는 화면 영역 (작업 영역)
    private IntPtr _carried, _carriedThumb;  // 끌고 가는 창: 페이지와 함께 밀리지 않고 실제 위치에 맨 위로 그린다

    public int PageWidth { get; private set; }
    /// <summary>준비할 때의 현재 데스크톱 번호. 페이지 번호는 이것을 0으로 한 상대 번호.</summary>
    public int Current { get; private set; } = -1;
    public int MinPage { get; private set; }
    public int MaxPage { get; private set; }
    public IntPtr Carried => _carried;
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

    /// <summary>숨긴 채로 썸네일을 준비한다 (세 손가락이 닿는 순간 호출). carry = 함께 데려갈, 끌고 있는 창.</summary>
    public bool Prepare(IntPtr carry = default)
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
        MinPage = -Current;
        MaxPage = count - 1 - Current;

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
        for (int page = MinPage; page <= MaxPage; page++) {
            if (progman != IntPtr.Zero)
                Register(progman, page);                 // 바탕화면 (배경 + 아이콘)
            foreach (var w in windows)
                if (w.Page == page && w.Hwnd != carry)
                    Register(w.Hwnd, page);
        }
        if (carry != IntPtr.Zero && DwmRegisterThumbnail(Handle, carry, out IntPtr id) == 0) {
            _carried = carry;                            // 마지막에 등록해 맨 위에 그려진다
            _carriedThumb = id;
        }
        Log.Write($"prepared desktop {Current} pages {MinPage}..{MaxPage} thumbs={_thumbs.Count} carry={_carried != IntPtr.Zero}");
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
        int desktop = VirtualDesktops.WindowDesktop(h);
        return desktop < 0 ? int.MinValue : desktop - Current;
    }

    private void Register(IntPtr source, int page)
    {
        if (DwmRegisterThumbnail(Handle, source, out IntPtr id) != 0)
            return;
        GetWindowRect(source, out var r);
        _thumbs.Add(new Thumb(id, page, new Rectangle(r.Left - _area.Left, r.Top - _area.Top, r.Width, r.Height)));
    }

    /// <summary>줄 전체를 x(px)에 놓고 그린다: 페이지 k는 x + k*폭. 렌더 스레드에서 호출.</summary>
    public void Render(double x)
    {
        int shift = (int)Math.Round(x);
        foreach (var t in _thumbs) {
            int left = t.Rect.X + t.Page * PageWidth + shift;
            Place(t.Id, left, t.Rect.Y, t.Rect.Width, t.Rect.Height);
        }
        if (_carriedThumb != IntPtr.Zero && GetWindowRect(_carried, out var r))   // 끌고 있으니 지금 위치 그대로
            Place(_carriedThumb, r.Left - _area.Left, r.Top - _area.Top, r.Width, r.Height);
    }

    private void Place(IntPtr thumb, int left, int top, int width, int height)
    {
        var p = new DWM_THUMBNAIL_PROPERTIES {
            dwFlags = DWM_TNP_RECTDESTINATION | DWM_TNP_VISIBLE | DWM_TNP_OPACITY,
            rcDestination = new RECT { Left = left, Top = top, Right = left + width, Bottom = top + height },
            opacity = 255,
            fVisible = left + width > 0 && left < _area.Width ? 1 : 0,
        };
        DwmUpdateThumbnailProperties(thumb, ref p);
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
        if (_carriedThumb != IntPtr.Zero)
            DwmUnregisterThumbnail(_carriedThumb);
        _carriedThumb = _carried = IntPtr.Zero;
    }
}
