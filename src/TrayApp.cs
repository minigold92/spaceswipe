using System.Drawing.Drawing2D;
using Microsoft.Win32;

namespace SpaceSwipe;

internal sealed class TrayApp : ApplicationContext
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    private readonly Settings _settings = Settings.Load();
    private readonly NotifyIcon _icon;
    private readonly Touchpad _touchpad;
    private readonly SwipeController _controller;
    private readonly ToolStripMenuItem _enabledItem, _startupItem;

    public TrayApp()
    {
        Log.Enabled = _settings.Debug;
        Log.Write($"start v{Application.ProductVersion}");
        _controller = new SwipeController(_settings);
        _touchpad = new Touchpad();
        _touchpad.Frame += f => {
            if (_settings.Enabled)
                _controller.Recognizer.OnFrame(f);
        };

        _enabledItem = new ToolStripMenuItem("세 손가락으로 데스크톱 전환", null, (_, _) => ToggleEnabled()) { Checked = _settings.Enabled };
        _startupItem = new ToolStripMenuItem("시작 시 자동 실행", null, (_, _) => ToggleStartup()) { Checked = IsStartupEnabled() };
        var menu = new ContextMenuStrip();
        menu.Items.Add(new ToolStripMenuItem($"SpaceSwipe v{Application.ProductVersion}") { Enabled = false });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(_enabledItem);
        menu.Items.Add(_startupItem);
        menu.Items.Add(new ToolStripMenuItem("Windows 터치패드 설정 열기", null, (_, _) => SystemGestures.OpenTouchpadSettings()));
        menu.Items.Add(new ToolStripMenuItem("설정 폴더 열기", null, (_, _) => {
            Directory.CreateDirectory(Settings.Dir);
            System.Diagnostics.Process.Start("explorer.exe", Settings.Dir);
        }));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("종료", null, (_, _) => ExitThread()));

        _icon = new NotifyIcon {
            Icon = MakeIcon(),
            Text = "SpaceSwipe: 세 손가락 좌우 = 데스크톱 전환",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _icon.DoubleClick += (_, _) => ToggleEnabled();
        _icon.BalloonTipClicked += (_, _) => SystemGestures.OpenTouchpadSettings();
        _controller.ExternalSwitch += WarnWindowsGestureOn;
    }

    /// <summary>
    /// 제스처 도중 데스크톱이 바깥에서 바뀜 = Windows 기본 세 손가락 밀기가 켜져 있음.
    /// (25H2 설정 앱은 이 값을 레지스트리 ThreeFingerSlideEnabled에 쓰지 않아 미리 확인할 방법이 없다; 실측)
    /// </summary>
    private void WarnWindowsGestureOn() =>
        _icon.ShowBalloonTip(10000, "SpaceSwipe",
            "Windows도 같은 동작으로 데스크톱을 넘기고 있습니다. 설정 → 터치패드 → 세 손가락 제스처 → "
            + "살짝 밀기를 '없음'으로 바꿔 주세요. (누르면 설정이 열립니다)", ToolTipIcon.Warning);

    private void ToggleEnabled()
    {
        _settings.Enabled = !_settings.Enabled;
        _settings.Save();
        _enabledItem.Checked = _settings.Enabled;
    }

    private static bool IsStartupEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue("SpaceSwipe") is string;
    }

    private void ToggleStartup()
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
        if (IsStartupEnabled())
            key.DeleteValue("SpaceSwipe", throwOnMissingValue: false);
        else
            key.SetValue("SpaceSwipe", $"\"{Application.ExecutablePath}\"");
        _startupItem.Checked = IsStartupEnabled();
    }

    protected override void ExitThreadCore()
    {
        _icon.Visible = false;
        _icon.Dispose();
        _touchpad.Dispose();
        _controller.Dispose();
        Log.Write("exit");
        base.ExitThreadCore();
    }

    /// <summary>트레이 아이콘: 나란히 놓인 두 화면과 좌우 화살표.</summary>
    private static Icon MakeIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp)) {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var fill = new SolidBrush(Color.FromArgb(0, 120, 212));
            using var pen = new Pen(Color.White, 2.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.FillRectangle(fill, 2, 7, 13, 18);
            g.FillRectangle(fill, 17, 7, 13, 18);
            g.DrawLine(pen, 8, 16, 24, 16);
            g.DrawLines(pen, new[] { new PointF(12, 12), new PointF(8, 16), new PointF(12, 20) });
            g.DrawLines(pen, new[] { new PointF(20, 12), new PointF(24, 16), new PointF(20, 20) });
        }
        return Icon.FromHandle(bmp.GetHicon());
    }
}
