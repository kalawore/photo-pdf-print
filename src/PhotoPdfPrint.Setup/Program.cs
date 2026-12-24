using System;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace PhotoPdfPrintSetup;

/// <summary>
/// Tiny elevated bootstrapper: runs a PowerShell script with administrator rights.
/// It carries a requireAdministrator manifest, so Windows shows the UAC prompt.
/// Usage: PhotoPdfPrintSetup.exe &lt;script.ps1&gt; [args...]
/// Exit code: 0 ok, 2 launch failed, 3/4 bad arguments, otherwise the script exit code.
/// </summary>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length < 1)
            return 3;
        string script = Path.GetFullPath(args[0]);
        if (!File.Exists(script))
            return 4;

        string ps = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
        if (!File.Exists(ps))
            ps = "powershell.exe";

        var extra = new StringBuilder();
        for (int i = 1; i < args.Length; i++)
        {
            extra.Append(" \"");
            extra.Append(args[i].Replace("\"", "\\\""));
            extra.Append('"');
        }

        var psi = new ProcessStartInfo
        {
            FileName = ps,
            Arguments = $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{script}\"{extra}",
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            WorkingDirectory = Path.GetDirectoryName(script) ?? Environment.CurrentDirectory,
        };
        try
        {
            using var p = Process.Start(psi);
            if (p == null) return 2;
            p.WaitForExit();
            return p.ExitCode;
        }
        catch (Exception ex)
        {
            try
            {
                File.AppendAllText(Path.Combine(Path.GetTempPath(), "PhotoPdfPrintSetup.error.log"),
                    $"[{DateTime.Now:o}] {ex}\r\n");
            }
            catch { }
            return 2;
        }
    }
}
