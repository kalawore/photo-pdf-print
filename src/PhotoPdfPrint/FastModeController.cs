using System.Diagnostics;
using Microsoft.Win32;

namespace PhotoPdfPrint;

/// <summary>
/// Manages the optional pre-warmed resident process (--daemon). Off by default; no process, no startup entry.
/// When the user enables "快速弹窗" in settings, a single hidden process is started (and registered in HKCU Run
/// so it survives logoff/reboot); disabling stops it and removes the startup entry.
/// </summary>
internal static class FastModeController
{
    internal const string MutexName = @"Local\PhotoPdfPrint.Daemon";
    internal const string StopEventName = @"Local\PhotoPdfPrint.DaemonStop";

    private const string RunValueName = "PhotoPdfPrintFastMode";
    internal static string PidFile => Path.Combine(AppPaths.BaseDir, "daemon.pid");

    /// <summary>True when a daemon process currently holds the single-instance mutex.</summary>
    public static bool IsRunning()
    {
        try
        {
            using var mutex = Mutex.OpenExisting(MutexName);
            bool acquired = mutex.WaitOne(0);
            if (acquired) mutex.ReleaseMutex();
            return !acquired; // held by the daemon
        }
        catch (WaitHandleCannotBeOpenedException)
        {
            return false;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Launches the hidden, pre-warmed daemon process if it is not already running.</summary>
    public static void Start()
    {
        if (IsRunning()) return;
        string? exe = Environment.ProcessPath;
        if (string.IsNullOrEmpty(exe) || !File.Exists(exe))
        {
            Logger.Warn("Cannot start fast mode: executable path unavailable.");
            return;
        }

        try
        {
            Process p = Process.Start(new ProcessStartInfo
            {
                FileName = exe,
                Arguments = "--daemon",
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
            }) ?? throw new InvalidOperationException("Process.Start returned null");
            Logger.Info($"Fast mode daemon launch requested (pid={p.Id}, exe='{exe}').");
        }
        catch (Exception ex)
        {
            Logger.Error("Starting fast mode daemon failed", ex);
        }
    }

    /// <summary>Signals the daemon to exit gracefully; falls back to terminating the --daemon process.</summary>
    public static void Stop()
    {
        try
        {
            using var ev = EventWaitHandle.OpenExisting(StopEventName);
            ev.Set();
        }
        catch
        {
            // daemon may already be gone
        }

        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (IsRunning() && sw.ElapsedMilliseconds < 2500)
        {
            Thread.Sleep(50);
        }

        if (IsRunning())
        {
            try
            {
                int pid = int.Parse(File.ReadAllText(PidFile).Trim());
                Process p = Process.GetProcessById(pid);
                if (p.ProcessName.Equals("PhotoPdfPrint", StringComparison.OrdinalIgnoreCase))
                {
                    p.Kill();
                    Logger.Warn("Force-stopped an unresponsive fast mode daemon.");
                }
            }
            catch (Exception ex)
            {
                Logger.Warn("Stopping fast mode daemon failed: " + ex.Message);
            }
        }
        TryDeletePidFile();
    }

    internal static void WritePid() => File.WriteAllText(PidFile, Environment.ProcessId.ToString());

    internal static void TryDeletePidFile()
    {
        try { if (File.Exists(PidFile)) File.Delete(PidFile); } catch { /* ignore */ }
    }

    /// <summary>Adds or removes the current-user logon startup entry for the daemon (no admin needed).</summary>
    public static void SetLogonStart(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Run", writable: true);
            if (key == null) return;
            if (enabled)
            {
                string? exe = Environment.ProcessPath;
                if (!string.IsNullOrEmpty(exe) && File.Exists(exe))
                    key.SetValue(RunValueName, $"\"{exe}\" --daemon", RegistryValueKind.String);
            }
            else
            {
                key.DeleteValue(RunValueName, false);
            }
        }
        catch (Exception ex)
        {
            Logger.Warn($"Updating fast-mode logon start failed: {ex.Message}");
        }
    }

    public static bool HasLogonStart()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
            return key?.GetValue(RunValueName) is string s && s.Contains("--daemon", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }
}
