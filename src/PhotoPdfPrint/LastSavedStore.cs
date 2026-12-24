using System.Text;
using System.Text.Json;

namespace PhotoPdfPrint;

/// <summary>Information about the most recent conversion, shared between the headless processor and the UI.</summary>
internal sealed class LastSavedInfo
{
    public DateTimeOffset SavedAt { get; set; }
    public bool Ok { get; set; }
    public string FileName { get; set; } = "";
    public string OutputPath { get; set; } = "";
    public int Pages { get; set; }
    public long SizeBytes { get; set; }
    public string Message { get; set; } = "";
}

internal static class LastSavedStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static void Save(LastSavedInfo info)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.BaseDir);
            string tmp = AppPaths.LastSavedFile + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(info, Options), new UTF8Encoding(false));
            File.Move(tmp, AppPaths.LastSavedFile, overwrite: true);
        }
        catch (Exception ex)
        {
            Logger.Warn("Saving last-saved info failed: " + ex.Message);
        }
    }

    public static LastSavedInfo? Load()
    {
        try
        {
            if (!File.Exists(AppPaths.LastSavedFile)) return null;
            return JsonSerializer.Deserialize<LastSavedInfo>(File.ReadAllText(AppPaths.LastSavedFile));
        }
        catch
        {
            return null;
        }
    }
}
