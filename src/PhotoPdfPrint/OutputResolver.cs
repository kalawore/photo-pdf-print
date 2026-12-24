namespace PhotoPdfPrint;

/// <summary>Decides where a converted PDF is written.</summary>
internal static class OutputResolver
{
    /// <summary>
    /// Fixed folder when config.OutputDir is set; otherwise "same folder as the source file" (best effort),
    /// falling back to Documents\Photo PDF Print.
    /// </summary>
    public static string Resolve(string title, AppConfig config)
    {
        string? fixedDir = AppPaths.NormalizeFolder(config.OutputDir);
        if (fixedDir != null) return fixedDir;

        string? sourceDir = SourceFileLocator.TryFindSourceDirectory(title);
        if (!string.IsNullOrEmpty(sourceDir))
        {
            try
            {
                if (Directory.Exists(sourceDir)) return sourceDir;
            }
            catch
            {
                // ignore and fall back
            }
        }
        return AppPaths.DefaultOutputDir;
    }
}
