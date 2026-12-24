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

    /// <summary>On-demand conversion started by the scheduled task when a print job finishes.</summary>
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

        bool light = ThemeHelper.IsLightTheme();
        Color accent = ThemeHelper.GetAccentColor();
        ThemeHelper.ApplyResources(Resources, light, accent);

        List<JobOutcome> outcomes;
        try
        {
            var processor = new Processor(AppConfig.Load(), light);
            outcomes = await processor.RunAsync();
        }
        catch (Exception ex)
        {
            Logger.Error("Process mode crashed", ex);
            outcomes = new List<JobOutcome> { new(false, "", 0, 0, ErrorText.Describe(ex)) };
        }

        JobOutcome? last = outcomes.LastOrDefault(o => !o.Cancelled);
        if (last == null)
        {
            // nothing to do, or the user cancelled the save window: exit silently
            Notifier.Dispose();
            Shutdown(0);
            return;
        }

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
