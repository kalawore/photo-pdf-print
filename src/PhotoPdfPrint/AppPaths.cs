namespace PhotoPdfPrint;

/// <summary>All paths used by the application. Everything lives under the current user's profile.</summary>
internal static class AppPaths
{
    public const string PrinterName = "Photo PDF Print";
    public const string AppDisplayName = "Photo PDF Print";
    public const string DefaultOutputFolderName = "Photo PDF Print";

    public static string BaseDir { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PhotoPdfPrint");

    public static string IncomingDir => Path.Combine(BaseDir, "incoming");

    /// <summary>Must match the printer's local port path (install.ps1 / uninstall.ps1 use the same path).</summary>
    public static string IncomingFile => Path.Combine(IncomingDir, "job.pdf");

    public static string WorkDir => Path.Combine(BaseDir, "work");
    public static string LogDir => Path.Combine(BaseDir, "logs");
    public static string LogFile => Path.Combine(LogDir, "app.log");
    public static string ConfigFile => Path.Combine(BaseDir, "config.json");

    /// <summary>Default output folder: "Documents\Photo PDF Print".</summary>
    public static string DefaultOutputDir { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), DefaultOutputFolderName);

    /// <summary>Where finished image PDFs are stored. Can be overridden through config.json / the settings window.</summary>
    public static string OutputDir { get; private set; } = DefaultOutputDir;

    public static void EnsureDirs()
    {
        Directory.CreateDirectory(BaseDir);
        Directory.CreateDirectory(IncomingDir);
        Directory.CreateDirectory(WorkDir);
        Directory.CreateDirectory(LogDir);
    }

    public static void EnsureOutputDir() => Directory.CreateDirectory(OutputDir);

    public static void ApplyConfig(AppConfig config)
    {
        string? custom = config.OutputDir?.Trim();
        if (string.IsNullOrEmpty(custom))
        {
            OutputDir = DefaultOutputDir;
            return;
        }

        try
        {
            string expanded = Environment.ExpandEnvironmentVariables(custom);
            OutputDir = Path.GetFullPath(expanded);
        }
        catch
        {
            OutputDir = DefaultOutputDir;
        }
    }
}
