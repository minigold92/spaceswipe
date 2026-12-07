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

        using var mutex = new Mutex(true, "SpaceSwipe.SingleInstance", out bool first);
        if (!first)
            return 0;
        Application.Run(new TrayApp());
        return 0;
    }
}
