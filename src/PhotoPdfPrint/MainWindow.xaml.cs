using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace PhotoPdfPrint;

public partial class MainWindow : Window
{
    private readonly bool _light;
    private AppConfig _config;
    private string _pendingOutputDir; // "" = follow source file
    private int _lastValidDpi = AppConfig.DefaultDpi;
    private string _lastSavedPath = "";
    private readonly DispatcherTimer _statusTimer;

    public MainWindow(bool light)
    {
        _light = light;
        _config = AppConfig.Load();
        _pendingOutputDir = _config.OutputDir ?? "";

        InitializeComponent();

        TitleBarIcon.Source = AppIcon.CreateBitmapSource(32);
        HeroIcon.Source = AppIcon.CreateBitmapSource(160);

        _lastValidDpi = _config.Dpi;
        DpiBox.Text = _config.Dpi.ToString();
        QualitySlider.Value = _config.JpegQuality;
        QualityValue.Text = _config.JpegQuality.ToString();
        UpdateDpiDescription(_config.Dpi);
        UpdateOutputUi();
        RefreshStatus();

        Loaded += (_, _) => RefreshStatus();

        _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _statusTimer.Tick += (_, _) => RefreshStatus();
        _statusTimer.Start();
        Closed += (_, _) => _statusTimer.Stop();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ThemeHelper.ApplyBackdrop(this, _light);
    }

    // ---------- title bar ----------

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2) e.Handled = true; // fixed-size window: never maximise on double click
    }

    private void MinButton_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

    // ---------- DPI number box ----------

    private void DpiBox_PreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        e.Handled = e.Text.Any(c => c < '0' || c > '9');
    }

    private void DpiBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (DpiDesc == null) return;
        if (int.TryParse(DpiBox.Text, out int value) && value >= AppConfig.MinDpi && value <= AppConfig.MaxDpi)
        {
            _lastValidDpi = value;
            UpdateDpiDescription(value);
        }
    }

    private void DpiBox_LostFocus(object sender, RoutedEventArgs e) => NormalizeDpiBox();

    private void DpiUp_Click(object sender, RoutedEventArgs e) => StepDpi(10);

    private void DpiDown_Click(object sender, RoutedEventArgs e) => StepDpi(-10);

    private void StepDpi(int delta)
    {
        int current = int.TryParse(DpiBox.Text, out int v) ? v : _lastValidDpi;
        int next = Math.Clamp(current + delta, AppConfig.MinDpi, AppConfig.MaxDpi);
        _lastValidDpi = next;
        DpiBox.Text = next.ToString();
        DpiBox.CaretIndex = DpiBox.Text.Length;
        UpdateDpiDescription(next);
    }

    private void NormalizeDpiBox()
    {
        int value = int.TryParse(DpiBox.Text, out int v) ? Math.Clamp(v, AppConfig.MinDpi, AppConfig.MaxDpi) : _lastValidDpi;
        _lastValidDpi = value;
        if (DpiBox.Text != value.ToString()) DpiBox.Text = value.ToString();
        UpdateDpiDescription(value);
    }

    private void UpdateDpiDescription(int dpi)
    {
        if (DpiDesc == null) return;
        int w = (int)Math.Round(210.0 / 25.4 * dpi);
        int h = (int)Math.Round(297.0 / 25.4 * dpi);
        DpiDesc.Text = $"数值越高越清晰、文件越大；{dpi} DPI 时 A4 页面约 {w} × {h} 像素。";
    }

    // ---------- JPEG quality ----------

    private void QualitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (QualityValue == null) return;
        QualityValue.Text = ((int)Math.Round(e.NewValue)).ToString();
    }

    // ---------- output folder ----------

    private void UpdateOutputUi()
    {
        if (string.IsNullOrWhiteSpace(_pendingOutputDir))
        {
            OutputModeText.Text = "跟随源文件";
            OutputPathText.Text = $"输出到被打印文件所在的文件夹；找不到源文件时保存到 文档\\{AppPaths.DefaultOutputFolderName}";
            ResetOutputButton.Visibility = Visibility.Collapsed;
        }
        else
        {
            OutputModeText.Text = "固定文件夹";
            OutputPathText.Text = _pendingOutputDir;
            ResetOutputButton.Visibility = Visibility.Visible;
        }
    }

    private void ChangeOutputButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "选择输出文件夹" };
        try
        {
            string current = string.IsNullOrWhiteSpace(_pendingOutputDir) ? AppPaths.DefaultOutputDir : _pendingOutputDir;
            dialog.InitialDirectory = Directory.Exists(current) ? current : AppPaths.DefaultOutputDir;
        }
        catch
        {
            dialog.InitialDirectory = AppPaths.DefaultOutputDir;
        }

        if (dialog.ShowDialog(this) == true && !string.IsNullOrWhiteSpace(dialog.FolderName))
        {
            _pendingOutputDir = dialog.FolderName;
            UpdateOutputUi();
        }
    }

    private void ResetOutputButton_Click(object sender, RoutedEventArgs e)
    {
        _pendingOutputDir = "";
        UpdateOutputUi();
    }

    // ---------- footer buttons ----------

    private void ResetButton_Click(object sender, RoutedEventArgs e)
    {
        _pendingOutputDir = "";
        _lastValidDpi = AppConfig.DefaultDpi;
        DpiBox.Text = AppConfig.DefaultDpi.ToString();
        QualitySlider.Value = AppConfig.DefaultQuality;
        QualityValue.Text = AppConfig.DefaultQuality.ToString();
        UpdateDpiDescription(AppConfig.DefaultDpi);
        UpdateOutputUi();
        ShowMessage("已恢复默认值，点击「保存并应用」后生效。", "info");
    }

    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        NormalizeDpiBox();
        if (!int.TryParse(DpiBox.Text, out int dpi) || dpi < AppConfig.MinDpi || dpi > AppConfig.MaxDpi)
        {
            ShowMessage($"请输入 {AppConfig.MinDpi}–{AppConfig.MaxDpi} 之间的分辨率。", "error");
            DpiBox.Focus();
            return;
        }

        int quality = (int)Math.Round(QualitySlider.Value);
        string outputDir = "";
        if (!string.IsNullOrWhiteSpace(_pendingOutputDir))
        {
            string? normalized = AppPaths.NormalizeFolder(_pendingOutputDir);
            if (normalized == null || !Path.IsPathRooted(normalized))
            {
                ShowMessage("输出文件夹路径无效，请重新选择。", "error");
                return;
            }
            try
            {
                Directory.CreateDirectory(normalized);
            }
            catch (Exception ex)
            {
                ShowMessage("无法使用该输出文件夹：" + ex.Message, "error");
                return;
            }
            outputDir = normalized;
        }

        var cfg = new AppConfig { Dpi = dpi, JpegQuality = quality, OutputDir = outputDir }.Normalize();
        AppConfig.Save(cfg);
        _config = cfg.Clone();
        _pendingOutputDir = cfg.OutputDir;
        UpdateOutputUi();
        ShowMessage("已保存并生效，下一个打印任务将使用新设置。", "success");
        RefreshStatus();
    }

    private void OpenOutputLink_Click(object sender, RoutedEventArgs e)
    {
        string folder = AppPaths.NormalizeFolder(_pendingOutputDir) ?? AppPaths.DefaultOutputDir;
        OpenInExplorer(folder);
    }

    private void OpenLogsLink_Click(object sender, RoutedEventArgs e) => OpenInExplorer(AppPaths.LogDir);

    private void OpenLastButton_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_lastSavedPath)) return;
        try
        {
            if (File.Exists(_lastSavedPath))
                Process.Start(new ProcessStartInfo { FileName = "explorer.exe", Arguments = $"/select,\"{_lastSavedPath}\"", UseShellExecute = true });
            else if (Directory.Exists(Path.GetDirectoryName(_lastSavedPath)))
                OpenInExplorer(Path.GetDirectoryName(_lastSavedPath)!);
        }
        catch (Exception ex)
        {
            Logger.Warn("OpenLastButton failed: " + ex.Message);
        }
    }

    private static void OpenInExplorer(string folder)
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

    // ---------- status / messages ----------

    private static Brush Res(string key) => (Brush)System.Windows.Application.Current.Resources["Brush." + key];

    private void ShowMessage(string text, string kind)
    {
        MessageText.Text = text;
        switch (kind)
        {
            case "success":
                MessageBar.Background = Res("SuccessBackground");
                MessageBar.BorderBrush = Res("SuccessStroke");
                MessageIcon.Text = "\uE73E";
                MessageIcon.Foreground = Res("SuccessText");
                break;
            case "error":
                MessageBar.Background = Res("ErrorBackground");
                MessageBar.BorderBrush = Res("ErrorStroke");
                MessageIcon.Text = "\uE783";
                MessageIcon.Foreground = Res("ErrorIcon");
                break;
            default:
                MessageBar.Background = Res("ControlFill");
                MessageBar.BorderBrush = Res("CardStroke");
                MessageIcon.Text = "\uE946";
                MessageIcon.Foreground = Res("AccentText");
                break;
        }
        MessageBar.Visibility = Visibility.Visible;
    }

    private void RefreshStatus()
    {
        try
        {
            bool installed = PrinterHelper.IsPrinterInstalled(AppPaths.PrinterName);
            if (installed)
            {
                PrinterDesc.Text = $"{AppPaths.PrinterName} · 已就绪，可随时打印";
                PrinterPillText.Text = "已安装";
                PrinterPill.Background = Res("PillSuccessBackground");
                PrinterPillText.Foreground = Res("PillSuccessText");
                PrinterDot.Fill = Res("Success");
            }
            else
            {
                PrinterDesc.Text = $"未检测到打印机 {AppPaths.PrinterName}，请重新运行安装程序";
                PrinterPillText.Text = "未安装";
                PrinterPill.Background = Res("PillErrorBackground");
                PrinterPillText.Foreground = Res("PillErrorText");
                PrinterDot.Fill = Res("Danger");
            }

            LastSavedInfo? info = LastSavedStore.Load();
            if (info == null)
            {
                LastSavedText.Text = "暂无记录";
                _lastSavedPath = "";
                OpenLastButton.Visibility = Visibility.Collapsed;
            }
            else if (!info.Ok)
            {
                LastSavedText.Text = $"上次转换失败（{info.SavedAt.ToLocalTime():MM-dd HH:mm}）：{info.Message}";
                _lastSavedPath = "";
                OpenLastButton.Visibility = Visibility.Collapsed;
            }
            else
            {
                LastSavedText.Text = $"{info.FileName}\n{info.SavedAt.ToLocalTime():yyyy-MM-dd HH:mm} · {info.Pages} 页 · {FormatSize(info.SizeBytes)}";
                _lastSavedPath = info.OutputPath;
                OpenLastButton.Visibility = File.Exists(info.OutputPath) ? Visibility.Visible : Visibility.Collapsed;
            }
        }
        catch (Exception ex)
        {
            Logger.Warn("RefreshStatus failed: " + ex.Message);
        }
    }

    private static string FormatSize(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:0.0} KB";
        return $"{bytes / (1024.0 * 1024.0):0.00} MB";
    }
}
