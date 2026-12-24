using System.Text.RegularExpressions;

namespace PhotoPdfPrint;

/// <summary>
/// Turns the print job title (the PDF /Title written by the printing application, e.g.
/// "Microsoft Word - 报告.docx" or "notes.txt - 记事本") into a friendly default file name for the save window.
/// </summary>
internal static class TitleCleaner
{
    private static readonly Regex AppPrefix = new(
        @"^(Microsoft\s+)?(Word|Excel|PowerPoint|Visio|Publisher|Access|Outlook|OneNote)\s*[-–—]\s*",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex AppSuffix = new(
        @"\s+[-–—]\s+(记事本|Notepad|Word|Excel|PowerPoint|写字板|WordPad|WPS\s*\S*|Google\s+Chrome|Microsoft\s+Edge|Mozilla\s+Firefox|Adobe\s+Acrobat[^-–—]*|Acrobat[^-–—]*|Foxit[^-–—]*)$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly string[] KnownExtensions =
    {
        ".docx", ".doc", ".xlsx", ".xls", ".pptx", ".ppt", ".pdf", ".txt", ".rtf", ".wps", ".et", ".dps",
        ".md", ".csv", ".odt", ".ods", ".odp", ".xps", ".oxps",
    };

    /// <summary>Strips application prefixes/suffixes so the title can be used as a file name.</summary>
    public static string CleanTitle(string? rawTitle)
    {
        if (string.IsNullOrWhiteSpace(rawTitle)) return "";
        string t = rawTitle.Trim().Trim('"', '\'', '“', '”');
        for (int i = 0; i < 3; i++)
        {
            string n = AppPrefix.Replace(t, "");
            if (n == t) break;
            t = n;
        }
        for (int i = 0; i < 3; i++)
        {
            string n = AppSuffix.Replace(t, "");
            if (n == t) break;
            t = n;
        }
        return t.Trim();
    }

    /// <summary>Default name shown in the save window: "{title}_{yyyyMMdd_HHmmss}.pdf".</summary>
    public static string BuildSuggestedFileName(string? rawTitle, DateTime now)
    {
        string name = CleanTitle(rawTitle);
        string ext = Path.GetExtension(name);
        if (!string.IsNullOrEmpty(ext) && KnownExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase))
            name = Path.GetFileNameWithoutExtension(name);
        string safeBase = ImagePdfConverter.SanitizeFileName(name);
        return $"{safeBase}_{now:yyyyMMdd_HHmmss}.pdf";
    }
}
