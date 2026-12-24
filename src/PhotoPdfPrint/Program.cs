namespace PhotoPdfPrint;

internal static class Program
{
    private const string MutexName = @"Local\PhotoPdfPrint.SingleInstance";
    private const string ShowSettingsEventName = @"Local\PhotoPdfPrint.ShowSettings";

    [STAThread]
    private static int Main(string[] args)
    {
        bool firstRun = args.Any(a => IsArg(a, "--first-run"));
        bool wantSettings = firstRun || args.Any(a => IsArg(a, "--settings"));

        using var mutex = new Mutex(initiallyOwned: true, MutexName, out bool createdNew);
        if (!createdNew)
        {
            // Another instance is already running as tray icon: ask it to bring up the settings window.
            if (wantSettings)
            {
                try
                {
                    using var ev = EventWaitHandle.OpenExisting(ShowSettingsEventName);
                    ev.Set();
                }
                catch
                {
                    // first instance may still be starting; nothing else to do
                }
            }
            return 0;
        }

        try
        {
            AppPaths.EnsureDirs();
            Logger.Init();
            AppConfig config = AppConfig.Load();
            AppPaths.ApplyConfig(config);
            AppPaths.EnsureOutputDir();

            using var showSettingsEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowSettingsEventName);

            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            Application.Run(new TrayApplicationContext(config, showSettingsEvent, announceReady: firstRun, openSettingsOnStart: wantSettings));
            return 0;
        }
        catch (Exception ex)
        {
            Logger.Error("Fatal error in Main", ex);
            return 1;
        }
    }

    private static bool IsArg(string arg, string name) => string.Equals(arg, name, StringComparison.OrdinalIgnoreCase);
}
