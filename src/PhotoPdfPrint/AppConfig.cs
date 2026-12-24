using System.Text;
using System.Text.Json;

namespace PhotoPdfPrint;

/// <summary>User adjustable settings stored in %LOCALAPPDATA%\PhotoPdfPrint\config.json.</summary>
internal sealed class AppConfig
{
    public const int MinDpi = 96;
    public const int MaxDpi = 600;
    public const int DefaultDpi = 200;
    public const int MinQuality = 30;
    public const int MaxQuality = 100;
    public const int DefaultQuality = 88;

    /// <summary>Rasterization resolution in dots per inch. 200 DPI gives a crisp, "photo-like" result.</summary>
    public int Dpi { get; set; } = DefaultDpi;

    /// <summary>JPEG quality (30-100) used for the page images inside the output PDF.</summary>
    public int JpegQuality { get; set; } = DefaultQuality;

    /// <summary>
    /// Output folder. Empty means the default behaviour: save next to the source file when it can be located,
    /// otherwise fall back to "Documents\Photo PDF Print". A non-empty value is a fixed folder.
    /// </summary>
    public string OutputDir { get; set; } = "";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public AppConfig Normalize()
    {
        Dpi = Math.Clamp(Dpi, MinDpi, MaxDpi);
        JpegQuality = Math.Clamp(JpegQuality, MinQuality, MaxQuality);
        OutputDir = (OutputDir ?? "").Trim();
        return this;
    }

    public AppConfig Clone() => new() { Dpi = Dpi, JpegQuality = JpegQuality, OutputDir = OutputDir };

    public static AppConfig CreateDefault() => new AppConfig().Normalize();

    public static AppConfig Load()
    {
        try
        {
            if (File.Exists(AppPaths.ConfigFile))
            {
                var cfg = JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(AppPaths.ConfigFile), JsonOptions);
                if (cfg != null) return cfg.Normalize();
            }
        }
        catch
        {
            // fall through to defaults
        }

        var defaults = CreateDefault();
        Save(defaults);
        return defaults;
    }

    /// <summary>Persists the configuration (atomic replace so a crash cannot leave a half written file).</summary>
    public static void Save(AppConfig config)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.BaseDir);
            string json = JsonSerializer.Serialize(config, JsonOptions);
            string tmp = AppPaths.ConfigFile + ".tmp";
            File.WriteAllText(tmp, json, new UTF8Encoding(false));
            File.Move(tmp, AppPaths.ConfigFile, overwrite: true);
        }
        catch (Exception ex)
        {
            Logger.Warn("Saving config failed: " + ex.Message);
        }
    }
}
