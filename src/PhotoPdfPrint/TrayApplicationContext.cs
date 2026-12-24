using System.Diagnostics;
using System.Drawing;

namespace PhotoPdfPrint;

/// <summary>Tray icon + background pipeline (intake watcher + conversion queue) + settings window.</summary>
internal sealed class TrayApplicationContext : ApplicationContext
{
    private volatile AppConfig _config;
    private readonly NotifyIcon _notifyIcon;
    private readonly Icon _icon;
    private readonly ConversionQueue _queue;
    private readonly IntakeService _intake;
    private readonly EventWaitHandle _showSettingsEvent;
    private readonly SynchronizationContext _uiContext;
    private SettingsForm? _settingsForm;
    private volatile string _lastSaved = "";
    private bool _disposed;

    public TrayApplicationContext(AppConfig config, EventWaitHandle showSettingsEvent, bool announceReady, bool openSettingsOnStart)
    {
        _config = config;
        _showSettingsEvent = showSettingsEvent;
        _icon = TrayIconFactory.Create();

        var menu = new ContextMenuStrip();
        var settingsItem = new ToolStripMenuItem("设置…") { Font = new Font(menu.Font, FontStyle.Bold) };
        settingsItem.Click += (_, _) => OpenSettings();
        var openItem = new ToolStripMenuItem("打开输出文件夹");
        openItem.Click += (_, _) => OpenFolder(AppPaths.OutputDir);
        var logsItem = new ToolStripMenuItem("打开日志文件夹");
        logsItem.Click += (_, _) => OpenFolder(AppPaths.LogDir);
        var aboutItem = new ToolStripMenuItem($"关于 {AppPaths.AppDisplayName}");
        aboutItem.Click += (_, _) => ShowAbout();
        var exitItem = new ToolStripMenuItem("退出");
        exitItem.Click += (_, _) => ExitThread();

        menu.Items.Add(settingsItem);
        menu.Items.Add(openItem);
        menu.Items.Add(logsItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(aboutItem);
        menu.Items.Add(exitItem);

        _notifyIcon = new NotifyIcon
        {
            Icon = _icon,
            Text = AppPaths.AppDisplayName,
            Visible = true,
            ContextMenuStrip = menu,
        };
        _notifyIcon.DoubleClick += (_, _) => OpenSettings();
        _notifyIcon.BalloonTipClicked += (_, _) => OpenFolder(AppPaths.OutputDir);

        // Installed by the WinForms message loop; fall back to a WinForms context created on this (UI) thread.
        _uiContext = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();

        AppPaths.EnsureDirs();
        AppPaths.EnsureOutputDir();

        _queue = new ConversionQueue(() => _config, OnSaved, OnFailed);
        _intake = new IntakeService(_queue);

        // Recover leftover jobs from a previous run (e.g. the app was closed while a job was pending)
        try
        {
            foreach (string leftover in Directory.GetFiles(AppPaths.WorkDir, "job_*.pdf").OrderBy(File.GetLastWriteTimeUtc))
            {
                Logger.Info($"Re-queue leftover job: {Path.GetFileName(leftover)}");
                _queue.Enqueue(leftover);
            }
            foreach (string tmp in Directory.GetFiles(AppPaths.OutputDir, "*.pdf.tmp"))
                ImagePdfConverter.TryDelete(tmp);
        }
        catch (Exception ex)
        {
            Logger.Warn("Recovery scan failed: " + ex.Message);
        }

        Logger.Info($"Tray application started. output='{AppPaths.OutputDir}' dpi={_config.Dpi} quality={_config.JpegQuality}");

        if (!PrinterHelper.IsPrinterInstalled(AppPaths.PrinterName))
        {
            Logger.Warn($"Printer '{AppPaths.PrinterName}' is not installed.");
            ShowBalloon($"{AppPaths.AppDisplayName} 未安装",
                $"未检测到打印机「{AppPaths.PrinterName}」，请重新运行安装程序。", ToolTipIcon.Warning);
        }
        else if (announceReady)
        {
            ShowBalloon($"{AppPaths.AppDisplayName} 已就绪",
                $"打印时选择「{AppPaths.PrinterName}」，图片版 PDF 会保存到：\n{AppPaths.OutputDir}", ToolTipIcon.Info);
        }

        // Later instances (e.g. a Start-menu shortcut running with --settings) signal this event.
        var listener = new Thread(ShowSettingsListenerLoop) { IsBackground = true, Name = "ShowSettingsListener" };
        listener.Start();

        if (openSettingsOnStart)
        {
            var timer = new System.Windows.Forms.Timer { Interval = 400 };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                timer.Dispose();
                OpenSettings();
            };
            timer.Start();
        }
    }

    private void ShowSettingsListenerLoop()
    {
        while (!_disposed)
        {
            try
            {
                if (!_showSettingsEvent.WaitOne(500)) continue;
                if (_disposed) break;
                PostToUi(OpenSettings);
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch (Exception ex)
            {
                Logger.Warn("ShowSettings listener: " + ex.Message);
            }
        }
    }

    private void OpenSettings()
    {
        if (_disposed) return;
        try
        {
            if (_settingsForm != null && !_settingsForm.IsDisposed)
            {
                if (_settingsForm.WindowState == FormWindowState.Minimized) _settingsForm.WindowState = FormWindowState.Normal;
                _settingsForm.Activate();
                _settingsForm.BringToFront();
                _settingsForm.RefreshStatus();
                return;
            }

            SettingsForm form = new(_icon, _config.Clone(), ApplySettings, () => OpenFolder(AppPaths.OutputDir), () => OpenFolder(AppPaths.LogDir), GetStatus);
            form.FormClosed += (_, _) =>
            {
                if (ReferenceEquals(_settingsForm, form)) _settingsForm = null;
            };
            _settingsForm = form;
            form.Show();
            form.Activate();
        }
        catch (Exception ex)
        {
            Logger.Error("OpenSettings failed", ex);
        }
    }

    /// <summary>Called by the settings window. Persists the config and swaps it in for the next print job.</summary>
    private string? ApplySettings(AppConfig newConfig)
    {
        newConfig.Normalize();
        try
        {
            AppPaths.ApplyConfig(newConfig);
            AppPaths.EnsureOutputDir();
        }
        catch (Exception ex)
        {
            return "无法使用该输出文件夹：" + ex.Message;
        }

        AppConfig.Save(newConfig);
        _config = newConfig.Clone();
        Logger.Info($"Settings applied: dpi={_config.Dpi}, quality={_config.JpegQuality}, output='{AppPaths.OutputDir}'");
        return null;
    }

    private SettingsStatus GetStatus() => new(PrinterHelper.IsPrinterInstalled(AppPaths.PrinterName), _lastSaved);

    private void OnSaved(ConvertResult result)
    {
        string name = Path.GetFileName(result.OutputPath);
        string when = DateTime.Now.ToString("HH:mm");
        _lastSaved = $"{name}（{when} · {result.Pages} 页 · {FormatSize(result.SizeBytes)}）";
        string text = $"{name}\n{result.Pages} 页 · {FormatSize(result.SizeBytes)} · 图片版 PDF";
        PostToUi(() =>
        {
            ShowBalloon("已保存图片版 PDF", text, ToolTipIcon.Info);
            try { _settingsForm?.RefreshStatus(); } catch { /* form may be closing */ }
        });
    }

    private void OnFailed(string jobFile, string message)
    {
        PostToUi(() => ShowBalloon("打印转换失败", message, ToolTipIcon.Warning));
    }

    private void PostToUi(Action action)
    {
        try
        {
            _uiContext.Post(_ =>
            {
                if (!_disposed) action();
            }, null);
        }
        catch (Exception ex)
        {
            Logger.Warn("PostToUi failed: " + ex.Message);
        }
    }

    private void ShowBalloon(string title, string text, ToolTipIcon icon)
    {
        try
        {
            if (text.Length > 250) text = text[..247] + "...";
            _notifyIcon.ShowBalloonTip(5000, title, text, icon);
        }
        catch (Exception ex)
        {
            Logger.Warn("ShowBalloonTip failed: " + ex.Message);
        }
    }

    private static string FormatSize(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:0.0} KB";
        return $"{bytes / (1024.0 * 1024.0):0.00} MB";
    }

    private void OpenFolder(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            Process.Start(new ProcessStartInfo { FileName = folder, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Logger.Warn($"Cannot open folder '{folder}': {ex.Message}");
        }
    }

    private void ShowAbout()
    {
        string version = typeof(TrayApplicationContext).Assembly.GetName().Version?.ToString(3) ?? "1.1.0";
        AppConfig cfg = _config;
        MessageBox.Show(
            $"{AppPaths.AppDisplayName} —— 图片版 PDF 虚拟打印机\n\n" +
            $"打印时选择「{AppPaths.PrinterName}」，打印内容会先按设定分辨率渲染成图片，再合成图片版 PDF 保存，\n" +
            "页面中不包含可选中的文字或矢量对象。\n\n" +
            $"输出文件夹：{AppPaths.OutputDir}\n分辨率：{cfg.Dpi} DPI　JPEG 质量：{cfg.JpegQuality}\n配置文件：{AppPaths.ConfigFile}\n版本：{version}",
            $"关于 {AppPaths.AppDisplayName}", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    protected override void Dispose(bool disposing)
    {
        if (!_disposed)
        {
            _disposed = true;
            if (disposing)
            {
                try { _intake.Dispose(); } catch { }
                try { _queue.Dispose(); } catch { }
                try { _notifyIcon.Visible = false; _notifyIcon.Dispose(); } catch { }
                try { _icon.Dispose(); } catch { }
            }
            base.Dispose(disposing);
        }
    }

    protected override void ExitThreadCore()
    {
        Logger.Info("Exit requested by user.");
        base.ExitThreadCore();
    }
}
