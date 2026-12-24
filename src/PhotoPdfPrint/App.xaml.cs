using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace PhotoPdfPrint;

public partial class App : Application
{
    private const string UiMutexName = @"Local\PhotoPdfPrint.Ui";
    private const string ActivateEventName = @"Local\PhotoPdfPrint.ActivateWindow";

    private Mutex? _uiMutex;
    private EventWaitHandle? _activateEvent;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        bool daemonMode = e.Args.Any(a => string.Equals(a, "--daemon", StringComparison.OrdinalIgnoreCase));
        if (daemonMode)
        {
            RunDaemonMode();
            return;
        }

        bool processMode = e.Args.Any(a => string.Equals(a, "--process", StringComparison.OrdinalIgnoreCase));
        if (processMode)
        {
            RunProcessMode();
            return;
        }

        // UI mode: a single settings window per session. Later launches bring the existing window to front.
        _uiMutex = new Mutex(true, UiMutexName, out bool createdNew);
        if (!createdNew)
        {
            try
            {
                using var ev = EventWaitHandle.OpenExisting(ActivateEventName);
                ev.Set();
            }
            catch
            {
                // first instance may still be starting
            }
            Shutdown(0);
            return;
        }

        ShutdownMode = ShutdownMode.OnMainWindowClose;
        AppPaths.EnsureDirs();
        Logger.Init();

        bool light = ThemeHelper.IsLightTheme();
        Color accent = ThemeHelper.GetAccentColor();
        ThemeHelper.ApplyResources(Resources, light, accent);

        _activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEventName);
        var listener = new Thread(() =>
        {
            while (true)
            {
                try
                {
                    if (!_activateEvent.WaitOne(1000)) continue;
                    Dispatcher.BeginInvoke(new Action(ActivateMainWindow));
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    Logger.Warn("Activate listener: " + ex.Message);
                }
            }
        })
        {
            IsBackground = true,
            Name = "ActivateWindowListener",
        };
        listener.Start();

        var window = new MainWindow(light);
        MainWindow = window;
        window.Show();
    }

    /// <summary>
    /// Optional pre-warmed resident process (--daemon), enabled through the "快速弹窗" setting.
    /// Sits idle with no window; watches the port file and pops the save window within milliseconds,
    /// with WPF XAML and JIT already warmed up. Exits when disabled in settings or signalled to stop.
    /// </summary>
    private async void RunDaemonMode()
    {
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        AppPaths.EnsureDirs();
        Logger.Init();

        using var mutex = new Mutex(false, FastModeController.MutexName);
        bool acquired;
        try { acquired = mutex.WaitOne(0); }
        catch (AbandonedMutexException) { acquired = true; }
        if (!acquired)
        {
            Logger.Info("Fast mode daemon is already running; exiting duplicate.");
            Shutdown(0);
            return;
        }

        try
        {
            FastModeController.WritePid();
            using var stopEvent = new EventWaitHandle(false, EventResetMode.ManualReset, FastModeController.StopEventName);

            bool light = ThemeHelper.IsLightTheme();
            ThemeHelper.ApplyResources(Resources, light, ThemeHelper.GetAccentColor());
            SaveWindow.WarmUp(light, AppConfig.Load());
            Logger.Info($"Fast mode daemon ready (pid={Environment.ProcessId}).");

            int idleTicks = 0;
            while (true)
            {
                if (stopEvent.WaitOne(120))
                {
                    Logger.Info("Fast mode daemon stop requested; exiting.");
                    break;
                }

                // Re-read config once per second; turning the switch off also ends the daemon.
                if (++idleTicks >= 8)
                {
                    idleTicks = 0;
                    if (!AppConfig.Load().FastMode)
                    {
                        Logger.Info("Fast mode disabled in config; daemon exiting.");
                        break;
                    }
                }

                bool hasJob = File.Exists(AppPaths.IncomingFile);
                if (!hasJob)
                {
                    try { hasJob = Directory.GetFiles(AppPaths.WorkDir, "job_*.pdf").Length > 0; } catch { /* ignore */ }
                }
                if (!hasJob) continue;

                try
                {
                    var processor = new Processor(AppConfig.Load(), light);
                    List<JobOutcome> outcomes = await processor.RunAsync();
                    NotifyOutcomes(outcomes, keepAlive: true);
                }
                catch (Exception ex)
                {
                    Logger.Error("Fast mode daemon job failed", ex);
                }
            }
        }
        finally
        {
            try { mutex.ReleaseMutex(); } catch { /* ignore */ }
            FastModeController.TryDeletePidFile();
            Notifier.Dispose();
            Shutdown(0);
        }
    }

    /// <summary>On-demand conversion started by the scheduled task when a print job is spooled / printed.</summary>
    private async void RunProcessMode()
    {
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        AppPaths.EnsureDirs();
        Logger.Init();
        try
        {
            TimeSpan up = DateTime.Now - Process.GetCurrentProcess().StartTime;
            Logger.Info($"Process mode: {up.TotalMilliseconds:0} ms since process creation");
        }
        catch
        {
            // ignore
        }

        // When fast mode is on, the resident daemon handles every job; do not pop a second window.
        if (FastModeController.IsRunning())
        {
            Logger.Info("Fast mode daemon is active; on-demand instance exiting.");
            Shutdown(0);
            return;
        }

        AppConfig config = AppConfig.Load();
        if (config.FastMode)
        {
            // Fast mode was enabled but the daemon is not alive (e.g. after a crash): wake it up and let
            // it handle this job instead of falling back to the slower cold-start path.
            Logger.Info("Fast mode enabled without a running daemon; starting daemon for this job.");
            FastModeController.Start();
            Shutdown(0);
            return;
        }

        bool light = ThemeHelper.IsLightTheme();
        Color accent = ThemeHelper.GetAccentColor();
        ThemeHelper.ApplyResources(Resources, light, accent);

        List<JobOutcome> outcomes;
        try
        {
            var processor = new Processor(config, light);
            outcomes = await processor.RunAsync();
        }
        catch (Exception ex)
        {
            Logger.Error("Process mode crashed", ex);
            outcomes = new List<JobOutcome> { new(false, "", 0, 0, ErrorText.Describe(ex)) };
        }

        if (!NotifyOutcomes(outcomes, keepAlive: false))
        {
            Notifier.Dispose();
            Shutdown(0);
            return;
        }

        // Keep the short-lived process alive long enough for the balloon to show, then exit completely.
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4.5) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            Notifier.Dispose();
            Shutdown(0);
        };
        timer.Start();
    }

    /// <summary>Shows a balloon for the last non-cancelled outcome. Returns true if the caller should linger.</summary>
    private static bool NotifyOutcomes(List<JobOutcome> outcomes, bool keepAlive)
    {
        JobOutcome? last = outcomes.LastOrDefault(o => !o.Cancelled);
        if (last == null) return false;

        if (last.Ok)
        {
            Notifier.Show("Photo PDF Print",
                $"已保存图片版 PDF：{Path.GetFileName(last.OutputPath)}（{last.Pages} 页）",
                System.Windows.Forms.ToolTipIcon.Info);
        }
        else
        {
            Notifier.Show("Photo PDF Print", "打印转换失败：" + last.Error, System.Windows.Forms.ToolTipIcon.Warning);
        }
        return keepAlive;
    }

    private void ActivateMainWindow()
    {
        if (MainWindow == null) return;
        if (MainWindow.WindowState == WindowState.Minimized) MainWindow.WindowState = WindowState.Normal;
        MainWindow.Activate();
        MainWindow.Topmost = true;
        MainWindow.Topmost = false;
        MainWindow.Focus();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Notifier.Dispose();
        try { _activateEvent?.Dispose(); } catch { /* ignore */ }
        try { _uiMutex?.ReleaseMutex(); } catch { /* ignore */ }
        try { _uiMutex?.Dispose(); } catch { /* ignore */ }
        base.OnExit(e);
    }
}
