using System.Text;

namespace PhotoPdfPrint;

/// <summary>Minimal thread-safe file logger with simple size based rotation.</summary>
internal static class Logger
{
    private static readonly object Gate = new();
    private const long MaxBytes = 2 * 1024 * 1024;

    public static void Init()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.LogDir);
            var fi = new FileInfo(AppPaths.LogFile);
            if (fi.Exists && fi.Length > MaxBytes)
            {
                var old = Path.ChangeExtension(AppPaths.LogFile, ".old.log");
                File.Delete(old);
                File.Move(AppPaths.LogFile, old);
            }
        }
        catch
        {
            // ignore
        }
    }

    public static void Info(string message) => Write("INFO ", message);

    public static void Warn(string message) => Write("WARN ", message);

    public static void Error(string message, Exception? ex = null)
        => Write("ERROR", ex == null ? message : $"{message} :: {ex.GetType().Name}: {ex.Message}");

    private static void Write(string level, string message)
    {
        try
        {
            string line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] [{level}] {message}{Environment.NewLine}";
            lock (Gate)
            {
                Directory.CreateDirectory(AppPaths.LogDir);
                File.AppendAllText(AppPaths.LogFile, line, Encoding.UTF8);
            }
        }
        catch
        {
            // logging must never crash the app
        }
    }
}
