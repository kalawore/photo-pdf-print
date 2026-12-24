using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PhotoPdfPrintSetup;

public partial class InstallerWindow : Window
{
    private readonly bool _uninstallMode;
    private readonly SetupEngine _engine;
    private readonly List<(TextBlock Glyph, TextBlock Text)> _stepRows = new();
    private readonly string _logPath;
    private readonly object _logGate = new();
    private bool _busy;
    private string _state = "";

    public InstallerWindow(bool uninstallMode)
    {
        InitializeComponent();
        _uninstallMode = uninstallMode;
        TitleBarIcon.Source = LoadIcon(32);
        HeroIcon.Source = LoadIcon(160);

        _logPath = uninstallMode
            ? Path.Combine(Path.GetTempPath(), "PhotoPdfPrint-uninstall.log")
            : Path.Combine(SetupEngine.LogDir, "install.log");
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_logPath)!);
            File.WriteAllText(_logPath, $"=== Photo PDF Print setup {SetupEngine.Version} {DateTime.Now:yyyy-MM-dd HH:mm:ss} (uninstall={uninstallMode}) ===\r\n");
        }
        catch
        {
            // logging is best effort
        }
        _engine = new SetupEngine(Log);

        Closing += (_, e) =>
        {
            if (_busy) e.Cancel = true;
        };
        Closed += (_, _) => OnClosedCleanup();
        Loaded += (_, _) =>
        {
            if (_uninstallMode) ShowUninstallConfirm();
            else BeginInstall();
        };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        InstallerTheme.ApplyBackdrop(this);
    }

    private static BitmapImage LoadIcon(int decodeSize)
    {
        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.UriSource = new Uri("pack://application:,,,/Assets/app.ico");
        bmp.DecodePixelWidth = decodeSize;
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.EndInit();
        bmp.Freeze();
        return bmp;
    }

    private static Brush Res(string key) => (Brush)System.Windows.Application.Current.Resources["Brush." + key];

    private void Log(string message)
    {
        try
        {
            lock (_logGate)
                File.AppendAllText(_logPath, $"[{DateTime.Now:HH:mm:ss.fff}] {message}\r\n");
        }
        catch
        {
            // ignore
        }
    }

    // ---------- title bar / window buttons ----------

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2) e.Handled = true;
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_busy) Close();
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_busy && _state == "uninstall-confirm") Close();
    }

    private void PrimaryButton_Click(object sender, RoutedEventArgs e)
    {
        switch (_state)
        {
            case "uninstall-confirm":
                BeginUninstall();
                break;
            case "done-install":
                if (LaunchCheck.IsChecked == true) LaunchApp();
                Close();
                break;
            case "failed":
            case "done-uninstall":
                Close();
                break;
        }
    }

    // ---------- install flow ----------

    private void BeginInstall()
    {
        _busy = true;
        _state = "installing";
        CloseButton.IsEnabled = false;
        TitleText.Text = "安装 Photo PDF Print";
        SubtitleText.Text = $"版本 {SetupEngine.Version} · 图片版 PDF 虚拟打印机";
        DescText.Text = "将安装虚拟打印机「Photo PDF Print」、按需转换任务与开始菜单快捷方式。\n" +
                        "默认输出到被打印文件所在的文件夹，找不到时保存到 文档\\Photo PDF Print。\n" +
                        "程序不常驻后台，也不开机自启，只在打印完成后短暂运行几秒。";
        InfoBar.Visibility = Visibility.Collapsed;
        LaunchCheck.Visibility = Visibility.Collapsed;
        CancelButton.Visibility = Visibility.Collapsed;
        PrimaryButton.Content = "正在安装…";
        PrimaryButton.IsEnabled = false;
        BuildSteps(SetupEngine.InstallStepTitles);

        var progress = new Progress<StepProgress>(p => SetStep(p.Index, p.Status));
        Task.Run(() => _engine.Install(progress))
            .ContinueWith(t => Dispatcher.BeginInvoke(new Action(() => OnInstallDone(t))));
    }

    private void OnInstallDone(Task<SetupOutcome> task)
    {
        _busy = false;
        CloseButton.IsEnabled = true;
        SetupOutcome outcome = task.IsFaulted
            ? new SetupOutcome(false, task.Exception?.GetBaseException().Message, -1)
            : task.Result;

        if (outcome.Ok)
        {
            _state = "done-install";
            TitleText.Text = "安装完成";
            SubtitleText.Text = "Photo PDF Print 已准备就绪";
            DescText.Text = "打印时选择「Photo PDF Print」，图片版 PDF 会保存到被打印文件所在文件夹；找不到时保存到 文档\\Photo PDF Print。\n" +
                            "打印完成后程序会短暂运行并自动退出，不会常驻后台。";
            LaunchCheck.Visibility = Visibility.Visible;
            LaunchCheck.IsChecked = true;
            PrimaryButton.Content = "完成";
            PrimaryButton.IsEnabled = true;
            PrimaryButton.Focus();
        }
        else
        {
            _state = "failed";
            ShowError("安装未完成：" + outcome.Error + "\n日志：" + _logPath);
            PrimaryButton.Content = "关闭";
            PrimaryButton.IsEnabled = true;
        }
    }

    // ---------- uninstall flow ----------

    private void ShowUninstallConfirm()
    {
        _busy = false;
        _state = "uninstall-confirm";
        TitleText.Text = "卸载 Photo PDF Print";
        SubtitleText.Text = $"版本 {SetupEngine.Version}";
        DescText.Text = "将移除虚拟打印机「Photo PDF Print」、按需转换任务、开始菜单快捷方式与程序文件。\n" +
                        "文档中的 PDF 和你的个人文件不会被删除。";
        InfoBar.Visibility = Visibility.Collapsed;
        LaunchCheck.Visibility = Visibility.Collapsed;
        CancelButton.Visibility = Visibility.Visible;
        CancelButton.Content = "取消";
        PrimaryButton.Content = "卸载";
        PrimaryButton.IsEnabled = true;
        PrimaryButton.Focus();
        BuildSteps(SetupEngine.UninstallStepTitles);
    }

    private void BeginUninstall()
    {
        _busy = true;
        _state = "uninstalling";
        CloseButton.IsEnabled = false;
        CancelButton.Visibility = Visibility.Collapsed;
        PrimaryButton.Content = "正在卸载…";
        PrimaryButton.IsEnabled = false;

        var progress = new Progress<StepProgress>(p => SetStep(p.Index, p.Status));
        Task.Run(() => _engine.Uninstall(progress))
            .ContinueWith(t => Dispatcher.BeginInvoke(new Action(() => OnUninstallDone(t))));
    }

    private void OnUninstallDone(Task<SetupOutcome> task)
    {
        _busy = false;
        CloseButton.IsEnabled = true;
        SetupOutcome outcome = task.IsFaulted
            ? new SetupOutcome(false, task.Exception?.GetBaseException().Message, -1)
            : task.Result;

        if (outcome.Ok)
        {
            _state = "done-uninstall";
            TitleText.Text = "已卸载";
            SubtitleText.Text = "Photo PDF Print 已从这台电脑移除";
            DescText.Text = "打印机、按需转换任务、开始菜单快捷方式与程序文件已清理。\n" +
                            "文档目录中已经生成的 PDF 未被改动。";
            PrimaryButton.Content = "完成";
            PrimaryButton.IsEnabled = true;
            PrimaryButton.Focus();
        }
        else
        {
            _state = "failed";
            ShowError("卸载未完成：" + outcome.Error + "\n日志：" + _logPath);
            PrimaryButton.Content = "关闭";
            PrimaryButton.IsEnabled = true;
        }
    }

    // ---------- steps UI ----------

    private void BuildSteps(string[] titles)
    {
        StepsPanel.Children.Clear();
        _stepRows.Clear();
        for (int i = 0; i < titles.Length; i++)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
            var glyph = new TextBlock
            {
                Text = "\u25CB",
                FontFamily = new FontFamily("Segoe UI Symbol"),
                FontSize = 14,
                Width = 24,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = Res("TextSecondary"),
            };
            var text = new TextBlock
            {
                Text = titles[i],
                FontSize = 13,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = Res("TextPrimary"),
            };
            row.Children.Add(glyph);
            row.Children.Add(text);
            StepsPanel.Children.Add(row);
            _stepRows.Add((glyph, text));
        }
    }

    private void SetStep(int index, string status)
    {
        if (index < 0 || index >= _stepRows.Count) return;
        var (glyph, text) = _stepRows[index];
        switch (status)
        {
            case "active":
                glyph.FontFamily = new FontFamily("Segoe Fluent Icons");
                glyph.FontSize = 13;
                glyph.Text = "\uE895";
                glyph.Foreground = Res("Accent");
                break;
            case "done":
                glyph.FontFamily = new FontFamily("Segoe Fluent Icons");
                glyph.FontSize = 13;
                glyph.Text = "\uE73E";
                glyph.Foreground = Res("Success");
                break;
            case "error":
                glyph.FontFamily = new FontFamily("Segoe Fluent Icons");
                glyph.FontSize = 13;
                glyph.Text = "\uE783";
                glyph.Foreground = Res("Danger");
                text.Foreground = Res("Danger");
                break;
            default:
                glyph.FontFamily = new FontFamily("Segoe UI Symbol");
                glyph.FontSize = 14;
                glyph.Text = "\u25CB";
                glyph.Foreground = Res("TextSecondary");
                break;
        }
    }

    private void ShowError(string text)
    {
        InfoText.Text = text;
        InfoBar.Visibility = Visibility.Visible;
    }

    // ---------- launch / cleanup ----------

    private void LaunchApp()
    {
        try
        {
            // explorer.exe runs as the logged-in (non-elevated) user, so the app starts with a normal token.
            Process.Start(new ProcessStartInfo("explorer.exe", "\"" + SetupEngine.AppExe + "\"") { UseShellExecute = true });
            Log("Launch requested: " + SetupEngine.AppExe);
        }
        catch (Exception ex)
        {
            Log("Launch failed: " + ex.Message);
        }
    }

    private void OnClosedCleanup()
    {
        if (!_uninstallMode) return;
        try
        {
            string self = Environment.ProcessPath ?? "";
            string temp = Path.GetTempPath();
            if (self.StartsWith(temp, StringComparison.OrdinalIgnoreCase) &&
                Path.GetFileName(self).StartsWith("PhotoPdfPrintUninstall-", StringComparison.OrdinalIgnoreCase))
            {
                Process.Start(new ProcessStartInfo("cmd.exe", $"/c ping -n 2 127.0.0.1 >nul & del /f /q \"{self}\"")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden,
                });
            }
        }
        catch
        {
            // the temp exe is harmless if it cannot delete itself right away
        }
    }
}
