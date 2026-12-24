using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace PhotoPdfPrint;

/// <summary>
/// Best-effort lookup of the folder that contains the document being printed.
/// Windows print jobs do not expose the source path, so we derive the file name from the print job title
/// ("Microsoft Word - report.docx", "notes.txt - 记事本", ...) and look for a file with that name first in the
/// recent items list and then in common user folders. If nothing matches, the caller falls back to the
/// default output folder.
/// </summary>
internal static class SourceFileLocator
{
    private static readonly Regex AppPrefix = new(
        @"^(Microsoft\s+)?(Word|Excel|PowerPoint|Visio|Publisher|Access|Outlook|OneNote)\s*[-–—]\s*",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex AppSuffix = new(
        @"\s+[-–—]\s+(记事本|Notepad|Word|Excel|PowerPoint|写字板|WordPad|WPS\s*\S*|Google\s+Chrome|Microsoft\s+Edge|Mozilla\s+Firefox|Adobe\s+Acrobat[^-–—]*|Acrobat[^-–—]*|Foxit[^-–—]*)$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly string[] GenericNames =
    {
        "无标题", "未命名", "文档", "文档1", "工作簿", "工作簿1", "演示文稿", "演示文稿1", "新建文档",
        "新建文本文档", "untitled", "document", "document1", "book1", "presentation1", "drawing1",
    };

    private static readonly string[] KnownExtensions =
    {
        ".docx", ".doc", ".xlsx", ".xls", ".pptx", ".ppt", ".pdf", ".txt", ".rtf", ".wps", ".et", ".dps",
        ".md", ".csv", ".odt", ".ods", ".odp", ".xps", ".oxps",
    };

    /// <summary>True when the extension belongs to a common printable document type.</summary>
    public static bool IsKnownDocumentExtension(string extension) =>
        !string.IsNullOrEmpty(extension) && KnownExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase);

    /// <summary>Strips application prefixes/suffixes so the title can be used for file names and matching.</summary>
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

    public static string? TryFindSourceDirectory(string? rawTitle)
    {
        try
        {
            return TryFindSourceDirectoryCore(rawTitle);
        }
        catch (Exception ex)
        {
            Logger.Warn("Source file lookup failed: " + ex.Message);
            return null;
        }
    }

    private static string? TryFindSourceDirectoryCore(string? rawTitle)
    {
        string cleaned = CleanTitle(rawTitle);
        if (cleaned.Length == 0 || cleaned.Length > 220) return null;

        // Some applications put the full path into the job title.
        try
        {
            if (Path.IsPathRooted(cleaned) && File.Exists(cleaned))
                return Path.GetDirectoryName(cleaned);
        }
        catch
        {
            // not a path
        }

        string fileName = Path.GetFileName(cleaned);
        if (string.IsNullOrWhiteSpace(fileName)) return null;
        string baseName = Path.GetFileNameWithoutExtension(fileName);
        string ext = Path.GetExtension(fileName);
        if (baseName.Length == 0) return null;
        if (GenericNames.Any(g => string.Equals(g, baseName, StringComparison.OrdinalIgnoreCase) ||
                                  string.Equals(g, fileName, StringComparison.OrdinalIgnoreCase)))
            return null;

        var candidates = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { fileName };
        if (string.IsNullOrEmpty(ext))
        {
            foreach (string e in KnownExtensions) candidates.Add(baseName + e);
        }

        string? fromRecent = FindInRecentItems(candidates);
        if (fromRecent != null) return Path.GetDirectoryName(fromRecent);

        string? fromFolders = FindInCommonFolders(candidates);
        if (fromFolders != null) return Path.GetDirectoryName(fromFolders);

        return null;
    }

    /// <summary>Checks the shell "Recent" shortcuts (newest first) for a target with one of the candidate names.</summary>
    private static string? FindInRecentItems(HashSet<string> candidates)
    {
        string recent = Environment.GetFolderPath(Environment.SpecialFolder.Recent);
        if (!Directory.Exists(recent)) return null;

        var links = new DirectoryInfo(recent).GetFiles("*.lnk")
            .OrderByDescending(f => f.LastWriteTimeUtc)
            .Take(250)
            .ToList();
        if (links.Count == 0) return null;

        Type? shellType = Type.GetTypeFromProgID("WScript.Shell");
        if (shellType == null) return null;
        object? shell = null;
        try
        {
            shell = Activator.CreateInstance(shellType);
            if (shell == null) return null;
            dynamic sh = shell;
            foreach (FileInfo link in links)
            {
                try
                {
                    dynamic sc = sh.CreateShortcut(link.FullName);
                    string target = (string)sc.TargetPath;
                    if (string.IsNullOrEmpty(target)) continue;
                    string name = Path.GetFileName(target);
                    if (name.Length == 0) continue;
                    if (candidates.Contains(name) && File.Exists(target))
                        return target;
                }
                catch
                {
                    // skip unreadable shortcut
                }
            }
        }
        finally
        {
            if (shell != null)
            {
                try { Marshal.FinalReleaseComObject(shell); } catch { /* ignore */ }
            }
        }
        return null;
    }

    /// <summary>Breadth-first search of Desktop / Documents / Downloads with a small time and item budget.</summary>
    private static string? FindInCommonFolders(HashSet<string> candidates)
    {
        var roots = new List<string>();
        void AddRoot(string? path)
        {
            if (!string.IsNullOrEmpty(path) && Directory.Exists(path) && !roots.Contains(path, StringComparer.OrdinalIgnoreCase))
                roots.Add(path);
        }
        AddRoot(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
        AddRoot(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
        AddRoot(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"));
        AddRoot(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "OneDrive", "Desktop"));
        AddRoot(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "OneDrive", "Documents"));
        if (roots.Count == 0) return null;

        var sw = Stopwatch.StartNew();
        var queue = new Queue<(string Dir, int Depth)>();
        foreach (string root in roots) queue.Enqueue((root, 0));
        var matches = new List<(string Path, DateTime Modified)>();
        int inspected = 0;
        const int MaxDepth = 4;
        const int MaxEntries = 30000;
        int MaxMs = 1500;

        while (queue.Count > 0 && sw.ElapsedMilliseconds < MaxMs && inspected < MaxEntries)
        {
            var (dir, depth) = queue.Dequeue();
            string[] files;
            try { files = Directory.GetFiles(dir); }
            catch { continue; }
            inspected += files.Length;
            foreach (string file in files)
            {
                if (candidates.Contains(Path.GetFileName(file)))
                {
                    try
                    {
                        var fi = new FileInfo(file);
                        matches.Add((file, fi.LastWriteTimeUtc));
                    }
                    catch
                    {
                        // ignore
                    }
                }
            }
            if (matches.Count >= 4) break;
            if (depth >= MaxDepth) continue;

            string[] subDirs;
            try { subDirs = Directory.GetDirectories(dir); }
            catch { continue; }
            foreach (string sub in subDirs)
            {
                try
                {
                    var di = new DirectoryInfo(sub);
                    if ((di.Attributes & (FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint)) != 0) continue;
                    string name = di.Name;
                    if (name.StartsWith('.') || string.Equals(name, "node_modules", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(name, "AppData", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(name, "$RECYCLE.BIN", StringComparison.OrdinalIgnoreCase))
                        continue;
                    queue.Enqueue((sub, depth + 1));
                }
                catch
                {
                    // skip
                }
            }
        }

        if (matches.Count == 0) return null;
        return matches.OrderByDescending(m => m.Modified).First().Path;
    }
}
