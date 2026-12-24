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

    /// <summary>Must match the printer's local port path (the installer creates the same path).</summary>
    public static string IncomingFile => Path.Combine(IncomingDir, "job.pdf");

    public static string WorkDir => Path.Combine(BaseDir, "work");
    public static string LogDir => Path.Combine(BaseDir, "logs");
    public static string LogFile => Path.Combine(LogDir, "app.log");
    public static string ConfigFile => Path.Combine(BaseDir, "config.json");
    public static string LastSavedFile => Path.Combine(BaseDir, "last-saved.json");

    /// <summary>Default folder for the save window: "Documents\Photo PDF Print".</summary>
    public static string DefaultOutputDir { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), DefaultOutputFolderName);

    public static void EnsureDirs()
    {
        Directory.CreateDirectory(BaseDir);
        Directory.CreateDirectory(IncomingDir);
        Directory.CreateDirectory(WorkDir);
        Directory.CreateDirectory(LogDir);
    }

    public static void EnsureDefaultOutputDir() => Directory.CreateDirectory(DefaultOutputDir);

    /// <summary>
    /// Folder the save window should open in: the folder pinned in settings, otherwise the folder of the
    /// last manual save, otherwise Documents\Photo PDF Print.
    /// </summary>
    public static string ResolveSaveFolder(AppConfig config)
    {
        if (NormalizeFolder(config.SaveDialogDir) is string pinned && Directory.Exists(pinned)) return pinned;
        if (NormalizeFolder(config.LastSaveDir) is string last && Directory.Exists(last)) return last;
        try { Directory.CreateDirectory(DefaultOutputDir); } catch { /* ignore */ }
        return DefaultOutputDir;
    }

    /// <summary>Expands environment variables and normalises a user supplied folder; returns null when unusable.</summary>
    public static string? NormalizeFolder(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder)) return null;
        try
        {
            string expanded = Environment.ExpandEnvironmentVariables(folder.Trim());
            return Path.GetFullPath(expanded);
        }
        catch
        {
            return null;
        }
    }
}
