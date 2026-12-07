using System.Text.Json;

namespace SpaceSwipe;

/// <summary>%APPDATA%\SpaceSwipe\settings.json</summary>
internal sealed class Settings
{
    public static string Dir { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SpaceSwipe");
    public static string FilePath => Path.Combine(Dir, "settings.json");

    /// <summary>세 손가락 좌우/위아래 제스처 사용</summary>
    public bool Enabled { get; set; } = true;
    /// <summary>터치패드 폭만큼 밀었을 때 화면 몇 개만큼 움직일지 (0.5~6)</summary>
    public double Gain { get; set; } = 2.0;
    /// <summary>제스처 단위 동작 기록 (SpaceSwipe.log). 손가락 좌표는 남기지 않음. 오류는 이 값과 상관없이 기록</summary>
    public bool Debug { get; set; }

    public static bool Exists => File.Exists(FilePath);

    private static readonly JsonSerializerOptions Json = new() {
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,    // 직접 고칠 때 // 주석과 끝 쉼표를 허용
        AllowTrailingCommas = true,
    };

    public static Settings Load() => TryRead(out var s) ? s : new Settings();

    /// <summary>파일에서 다시 읽는다. 읽지 못하면(저장 도중, 잘못된 형식) 지금 값을 그대로 두고 false.</summary>
    public bool Reload()
    {
        if (!TryRead(out var s))
            return false;
        Enabled = s.Enabled;
        Gain = s.Gain;
        Debug = s.Debug;
        return true;
    }

    private static bool TryRead(out Settings settings)
    {
        settings = new Settings();
        try {
            if (!File.Exists(FilePath))
                return false;
            settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath), Json) ?? new Settings();
            settings.Gain = Math.Clamp(settings.Gain, 0.5, 6);
            return true;
        } catch (Exception e) {
            Log.Error("settings load failed: " + e.Message);
            settings = new Settings();
            return false;
        }
    }

    public void Save()
    {
        Directory.CreateDirectory(Dir);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json));
    }
}

internal static class Log
{
    public static bool Enabled { get; set; }

    public static void Write(string message)
    {
        if (!Enabled)
            return;
        try {
            Directory.CreateDirectory(Settings.Dir);
            File.AppendAllText(Path.Combine(Settings.Dir, "SpaceSwipe.log"), $"{DateTime.Now:HH:mm:ss.fff} {message}{Environment.NewLine}");
        } catch {
            // 로그 실패로 동작을 멈추지 않는다
        }
    }

    /// <summary>오류는 Debug가 꺼져 있어도 남긴다 (문제 제보용).</summary>
    public static void Error(string message)
    {
        bool was = Enabled;
        Enabled = true;
        Write("ERROR " + message);
        Enabled = was;
    }
}
