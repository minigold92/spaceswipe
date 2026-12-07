using System.Runtime.InteropServices;

namespace SpaceSwipe;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Error("crash: " + e.ExceptionObject);
        ApplicationConfiguration.Initialize();
        if (args.Length > 0 && args[0] == "--simulate")
            return DevModes.Simulate(args[1..]);
        if (args.Length > 0 && args[0] == "--touch-log")
            return DevModes.TouchLog(args[1..]);
        if (args.Length > 0 && args[0] == "--record")
            return DevModes.Record(args[1..]);

        if (!NativeLibrary.TryLoad("vcruntime140.dll", out _)) {
            // VirtualDesktopAccessor.dll이 필요로 한다. 없으면 "DLL을 찾을 수 없음"으로만 보이므로 미리 안내
            var answer = MessageBox.Show(
                "SpaceSwipe를 실행하려면 Microsoft Visual C++ 재배포 가능 패키지(x64)가 필요합니다.\n\n다운로드 페이지를 열까요?",
                "SpaceSwipe", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (answer == DialogResult.Yes)
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                    "https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist") { UseShellExecute = true });
            return 1;
        }

        using var mutex = new Mutex(true, "SpaceSwipe.SingleInstance", out bool first);
        if (!first)
            return 0;
        Application.Run(new TrayApp());
        return 0;
    }
}
