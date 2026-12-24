using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace PhotoPdfPrint;

/// <summary>
/// WinUI-styled "save" window shown whenever a print job finishes. The pages are rendered in the background
/// while the user picks a file name and folder; a preview of the first page and the page count / size are
/// shown as soon as rendering completes. Cancel discards the job, Save writes the image-only PDF.
/// </summary>
public partial class SaveWindow : Window
{
    private readonly bool _light;
    private readonly AppConfig _config;
    private readonly Task<ConvertedDocument> _renderTask;
    private readonly CancellationTokenSource _cts = new();
    private readonly string _initialFolder;

    private ConvertedDocument? _doc;
    private bool _busy;
    private bool _allowClose;
    private bool _renderFailed;
    private string _confirmedOverwrite = "";
    private string _messageKind = "";

    /// <summary>Chosen output path (valid when ShowDialog() returned true).</summary>
    internal string ResultPath { get; private set; } = "";

    /// <summary>Rendered document written to <see cref="ResultPath"/>.</summary>
    internal ConvertedDocument? ResultDocument { get; private set; }

    internal SaveWindow(bool light, AppConfig config, string jobPath, string suggestedFileName, string initialFolder)
    {
        _light = light;
        _config = config;
        _initialFolder = initialFolder;

        InitializeComponent();

        TitleBarIcon.Source = AppIcon.CreateBitmapSource(32);
        FileNameBox.Text = suggestedFileName;
        FolderBox.Text = initialFolder;
        InfoText.Text = $"正在生成页面图片（{config.Dpi} DPI）…";

        var progress = new Progress<(int Done, int Total)>(OnRenderProgress);
        _renderTask = Task.Run(() => ImagePdfConverter.RenderAsync(jobPath, config, progress, _cts.Token));
        _ = ObserveRenderAsync();

        Loaded += OnLoaded;
        Closing += OnClosing;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ThemeHelper.ApplyBackdrop(this, _light);
        // Bring the window to the front even though the process was started by the Task Scheduler; drop the
        // topmost flag as soon as the user switches to another window.
        Topmost = true;
        Deactivated += (_, _) => Topmost = false;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Activate();
        FileNameBox.Focus();
        string name = FileNameBox.Text ?? "";
        int len = name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) ? name.Length - 4 : name.Length;
        FileNameBox.Select(0, len);
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Key == Key.Escape && !_busy)
        {
            e.Handled = true;
            Close();
        }
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_busy && !_allowClose)
        {
            e.Cancel = true;
            return;
        }
        try { _cts.Cancel(); } catch { /* ignore */ }
    }

    // ---------- rendering ----------

    private async Task ObserveRenderAsync()
    {
        try
        {
            ConvertedDocument doc = await _renderTask;
            _doc = doc;
            ApplyDocument(doc);
        }
        catch (OperationCanceledException)
        {
            // the window is closing
        }
        catch (Exception ex)
        {
            _renderFailed = true;
            Logger.Error("Rendering print job failed", ex);
            InfoText.Text = "无法生成页面图片";
            PlaceholderText.Text = "生成失败";
            ShowMessage("无法把本次打印内容转换为图片：" + ErrorText.Describe(ex), "error");
            SaveButton.IsEnabled = false;
            CancelButton.Content = "关闭";
            CancelButton.Focus();
        }
    }

    private void OnRenderProgress((int Done, int Total) p)
    {
        if (_doc != null || _renderFailed || _busy) return;
        InfoText.Text = p.Total > 1 ? $"正在生成页面图片 {p.Done}/{p.Total} 页…" : "正在生成页面图片…";
    }

    private void ApplyDocument(ConvertedDocument doc)
    {
        if (_busy || _renderFailed) return;
        string pages = doc.Pages.Count == 1 ? "1 页" : $"{doc.Pages.Count} 页";
        InfoText.Text = $"共 {pages} · {doc.Dpi:0} DPI · JPEG 质量 {_config.JpegQuality} · 约 {FormatSize(doc.ApproxBytes)}";
        if (doc.PreviewJpeg.Length == 0) return;
        try
        {
            var bmp = new BitmapImage();
            using (var ms = new MemoryStream(doc.PreviewJpeg))
            {
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.DecodePixelWidth = 240;
                bmp.StreamSource = ms;
                bmp.EndInit();
            }
            bmp.Freeze();
            PreviewImage.Source = bmp;
            PreviewFrame.Visibility = Visibility.Visible;
            PreviewPlaceholder.Visibility = Visibility.Collapsed;
        }
        catch (Exception ex)
        {
            Logger.Warn("Preview decode failed: " + ex.Message);
        }
    }

    // ---------- interactions ----------

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2) e.Handled = true; // fixed-size window: never maximise on double click
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

    private void CancelButton_Click(object sender, RoutedEventArgs e) => Close();

    private void BrowseButton_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        var dialog = new OpenFolderDialog { Title = "选择保存文件夹" };
        try
        {
            string current = (FolderBox.Text ?? "").Trim();
            dialog.InitialDirectory = Directory.Exists(current) ? current : _initialFolder;
        }
        catch
        {
            dialog.InitialDirectory = _initialFolder;
        }
        if (dialog.ShowDialog(this) == true && !string.IsNullOrWhiteSpace(dialog.FolderName))
        {
            FolderBox.Text = dialog.FolderName;
            FolderBox.CaretIndex = FolderBox.Text.Length;
        }
    }

    private void Input_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!IsInitialized || SaveButton == null || _busy || _renderFailed) return;
        if (_confirmedOverwrite.Length > 0)
        {
            _confirmedOverwrite = "";
            SaveButton.Content = "保存";
        }
        if (_messageKind is "warn" or "error") HideMessage();
    }

    private async void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _renderFailed) return;

        string folderText = (FolderBox.Text ?? "").Trim().Trim('"');
        if (folderText.Length == 0)
        {
            ShowMessage("请填写保存位置（完整的文件夹路径）。", "error");
            FolderBox.Focus();
            return;
        }
        if (!Path.IsPathRooted(folderText))
        {
            ShowMessage(@"保存位置需要是完整路径，例如 D:\文档 或 C:\Users\你的名字\Desktop。", "error");
            FolderBox.Focus();
            FolderBox.SelectAll();
            return;
        }
        string folder;
        try
        {
            folder = Path.GetFullPath(Environment.ExpandEnvironmentVariables(folderText));
        }
        catch
        {
            ShowMessage("保存位置路径无效，请重新选择。", "error");
            FolderBox.Focus();
            return;
        }

        string fileName = (FileNameBox.Text ?? "").Trim();
        if (fileName.Length == 0)
        {
            ShowMessage("请输入文件名。", "error");
            FileNameBox.Focus();
            return;
        }
        if (fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            ShowMessage(@"文件名不能包含这些字符：\ / : * ? "" < > |", "error");
            FileNameBox.Focus();
            return;
        }
        fileName = fileName.TrimEnd('.', ' ');
        if (fileName.Length == 0)
        {
            ShowMessage("请输入有效的文件名。", "error");
            FileNameBox.Focus();
            return;
        }
        if (!fileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) fileName += ".pdf";

        string target = Path.Combine(folder, fileName);

        if (File.Exists(target) && !string.Equals(_confirmedOverwrite, target, StringComparison.OrdinalIgnoreCase))
        {
            _confirmedOverwrite = target;
            SaveButton.Content = "覆盖保存";
            ShowMessage($"「{fileName}」已经存在。再点一次「覆盖保存」将替换它；修改文件名或位置会取消覆盖。", "warn");
            return;
        }

        _busy = true;
        SetInputsEnabled(false);
        CancelButton.IsEnabled = false;
        SaveButton.Content = "正在保存…";
        if (_messageKind == "warn") HideMessage();
        try
        {
            ConvertedDocument doc = await _renderTask;
            await Task.Run(() => ImagePdfConverter.WritePdf(doc, target));

            ResultPath = target;
            ResultDocument = doc;
            _allowClose = true;
            _busy = false;
            DialogResult = true;
        }
        catch (Exception ex)
        {
            _busy = false;
            _allowClose = false;
            Logger.Error($"Saving '{target}' failed", ex);
            if (_renderTask.IsFaulted || _renderTask.IsCanceled)
            {
                _renderFailed = true;
                SaveButton.IsEnabled = false;
                CancelButton.IsEnabled = true;
                CancelButton.Content = "关闭";
                CancelButton.Focus();
                InfoText.Text = "无法生成页面图片";
                PlaceholderText.Text = "生成失败";
                ShowMessage("无法把本次打印内容转换为图片：" + ErrorText.Describe(ex), "error");
            }
            else
            {
                SetInputsEnabled(true);
                CancelButton.IsEnabled = true;
                SaveButton.Content = string.Equals(_confirmedOverwrite, target, StringComparison.OrdinalIgnoreCase) ? "覆盖保存" : "保存";
                ShowMessage("保存失败：" + ErrorText.Describe(ex), "error");
            }
        }
    }

    private void SetInputsEnabled(bool enabled)
    {
        FileNameBox.IsEnabled = enabled;
        FolderBox.IsEnabled = enabled;
        BrowseButton.IsEnabled = enabled;
        SaveButton.IsEnabled = enabled;
    }

    // ---------- inline message ----------

    private static Brush Res(string key) => (Brush)Application.Current.Resources["Brush." + key];

    private void ShowMessage(string text, string kind)
    {
        _messageKind = kind;
        MessageText.Text = text;
        MessageBar.Visibility = Visibility.Visible;
        switch (kind)
        {
            case "warn":
                MessageBar.Background = Res("WarningBackground");
                MessageBar.BorderBrush = Res("WarningStroke");
                MessageIcon.Text = "\uE7BA";
                MessageIcon.Foreground = Res("WarningText");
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
    }

    private void HideMessage()
    {
        MessageBar.Visibility = Visibility.Collapsed;
        _messageKind = "";
    }

    private static string FormatSize(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:0.0} KB";
        return $"{bytes / (1024.0 * 1024.0):0.00} MB";
    }
}
