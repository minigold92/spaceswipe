using Microsoft.Win32;

namespace SpaceSwipe;

internal sealed class TrayApp : ApplicationContext
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string RepoUrl = "https://github.com/minigold92/spaceswipe";

    private readonly Settings _settings = Settings.Load();
    private readonly NotifyIcon _icon;
    private readonly Touchpad _touchpad;
    private readonly SwipeController _controller;
    private readonly ToolStripMenuItem _enabledItem, _startupItem;
    private readonly FileSystemWatcher _settingsWatcher;
    private readonly System.Windows.Forms.Timer _reloadTimer = new() { Interval = 300 };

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
        menu.Items.Add(new ToolStripMenuItem($"SpaceSwipe v{Application.ProductVersion}", null, (_, _) => Open(RepoUrl)));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(_enabledItem);
        menu.Items.Add(_startupItem);
        menu.Items.Add(new ToolStripMenuItem("Windows 터치패드 설정 열기", null, (_, _) => SystemGestures.OpenTouchpadSettings()));
        menu.Items.Add(new ToolStripMenuItem("설정 파일 열기", null, (_, _) => {
            if (!Settings.Exists)
                _settings.Save();
            System.Diagnostics.Process.Start("notepad.exe", $"\"{Settings.FilePath}\"");
        }));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("SpaceSwipe 제거…", null, (_, _) => Uninstall()));
        menu.Items.Add(new ToolStripMenuItem("종료", null, (_, _) => ExitThread()));

        _icon = new NotifyIcon {
            Icon = LoadIcon(),
            Text = "SpaceSwipe: 세 손가락 좌우 = 데스크톱 전환",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _icon.DoubleClick += (_, _) => ToggleEnabled();
        _icon.BalloonTipClicked += (_, _) => SystemGestures.OpenTouchpadSettings();
        _controller.ExternalSwitch += () => Hint(
            "Windows도 같은 동작으로 데스크톱을 넘기고 있습니다. " + TurnOffWindowsGesture, ToolTipIcon.Warning);
        Application.ThreadException += (_, e) => {
            Log.Error("ui: " + e.Exception);
            _controller.Recover();
        };
        RefreshStartupPath();
        if (!Settings.Exists) {                 // 처음 실행
            _settings.Save();
            Hint("트레이에서 실행 중입니다. " + TurnOffWindowsGesture, ToolTipIcon.Info);
        }
        // 설정 파일을 고쳐 저장하면 다시 시작하지 않아도 바로 적용 (메모장 저장은 여러 번의 변경 알림으로 오므로 잠깐 모아서)
        Directory.CreateDirectory(Settings.Dir);
        var ui = SynchronizationContext.Current!;
        _reloadTimer.Tick += (_, _) => ReloadSettings();
        _settingsWatcher = new FileSystemWatcher(Settings.Dir, "settings.json") {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
            EnableRaisingEvents = true,
        };
        FileSystemEventHandler changed = (_, _) => ui.Post(_ => { _reloadTimer.Stop(); _reloadTimer.Start(); }, null);
        _settingsWatcher.Changed += changed;
        _settingsWatcher.Created += changed;
        _settingsWatcher.Renamed += (s, e) => changed(s, e);
    }

    private void ReloadSettings()
    {
        _reloadTimer.Stop();
        if (!_settings.Reload()) {
            Hint("설정 파일을 읽지 못해 이전 설정을 그대로 씁니다. 형식을 확인해 주세요.", ToolTipIcon.Warning);
            return;
        }
        Log.Enabled = _settings.Debug;
        _enabledItem.Checked = _settings.Enabled;
        Log.Write($"settings reloaded (enabled={_settings.Enabled} gain={_settings.Gain})");
    }

    private static void Open(string url) =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });

    /// <summary>
    /// Windows 기본 세 손가락 밀기가 켜져 있으면 SpaceSwipe와 함께 데스크톱을 넘긴다. 25H2 설정 앱은 이 값을
    /// 레지스트리 ThreeFingerSlideEnabled에 쓰지 않아 미리 확인할 방법이 없으므로 처음 실행할 때와 겹친 것을 본 때 안내한다.
    /// </summary>
    private const string TurnOffWindowsGesture =
        "설정 → 터치패드에서 세 손가락 제스처의 살짝 밀기와, 네 손가락 제스처의 탭·살짝 밀기를 '없음'으로 바꿔 주세요. (누르면 설정이 열립니다)";

    /// <summary>알림을 누르면 터치패드 설정이 열린다.</summary>
    private void Hint(string text, ToolTipIcon icon) => _icon.ShowBalloonTip(10000, "SpaceSwipe", text, icon);

    private void ToggleEnabled()
    {
        _settings.Enabled = !_settings.Enabled;
        _settings.Save();
        _enabledItem.Checked = _settings.Enabled;
        if (_settings.Enabled)
            Hint("켜졌습니다. Windows 기본 제스처와 겹치지 않도록 " + TurnOffWindowsGesture, ToolTipIcon.Info);
        else
            Hint("꺼졌습니다. Windows 기본 세 손가락 제스처를 쓰려면 설정 → 터치패드 → 세 손가락 제스처 → "
                + "살짝 밀기를 다시 골라 주세요. (누르면 설정이 열립니다)", ToolTipIcon.Info);
    }

    /// <summary>exe를 옮겼으면 자동 실행이 옛 경로를 가리키지 않도록 지금 위치로 맞춘다.</summary>
    private static void RefreshStartupPath()
    {
        string expected = $"\"{Application.ExecutablePath}\"";
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        if (key?.GetValue("SpaceSwipe") is string current && current != expected)
            key.SetValue("SpaceSwipe", expected);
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

    /// <summary>
    /// 이 앱이 남긴 것을 지운다: 자동 실행 등록, 설정 폴더. Windows 제스처는 사용자가 되돌리도록 설정을 열고,
    /// exe는 실행 중이라 스스로 지우지 않고 폴더를 열어 둔다 (자기 삭제는 백신이 의심하는 동작이다).
    /// </summary>
    private void Uninstall()
    {
        var answer = MessageBox.Show(
            "SpaceSwipe를 제거할까요?\n\n"
            + "• 시작 시 자동 실행 등록과 설정 폴더(%APPDATA%\\SpaceSwipe)를 지웁니다.\n"
            + "• Windows 터치패드 설정을 엽니다. 세 손가락 제스처의 살짝 밀기를 원래대로 골라 주세요.\n"
            + "• SpaceSwipe를 종료하고 exe가 있는 폴더를 엽니다. exe 파일은 직접 지워 주세요.",
            "SpaceSwipe 제거", MessageBoxButtons.OKCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
        if (answer != DialogResult.OK)
            return;
        using (var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true))
            key?.DeleteValue("SpaceSwipe", throwOnMissingValue: false);
        _settingsWatcher.EnableRaisingEvents = false;
        Log.Enabled = false;
        try {
            Directory.Delete(Settings.Dir, recursive: true);
        } catch (DirectoryNotFoundException) {
        } catch (Exception e) {
            MessageBox.Show($"설정 폴더를 지우지 못했습니다: {e.Message}\n{Settings.Dir}", "SpaceSwipe 제거",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        SystemGestures.OpenTouchpadSettings();
        System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{Application.ExecutablePath}\"");
        ExitThread();
    }

    protected override void ExitThreadCore()
    {
        _settingsWatcher.Dispose();
        _reloadTimer.Dispose();
        _icon.Visible = false;
        _icon.Dispose();
        _touchpad.Dispose();
        _controller.Dispose();
        Log.Write("exit");
        base.ExitThreadCore();
    }

    /// <summary>exe에 들어 있는 아이콘 (나란히 놓인 두 화면과 좌우 화살표), 트레이 크기로.</summary>
    private static Icon LoadIcon()
    {
        using var s = typeof(TrayApp).Assembly.GetManifestResourceStream("SpaceSwipe.ico")!;
        return new Icon(s, SystemInformation.SmallIconSize);
    }
}
