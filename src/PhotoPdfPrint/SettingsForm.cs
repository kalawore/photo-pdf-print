using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace PhotoPdfPrint;

/// <summary>Snapshot of runtime state shown in the settings window.</summary>
internal sealed record SettingsStatus(bool PrinterInstalled, string LastSaved);

/// <summary>
/// Settings window: tune DPI, JPEG quality and output folder. Changes are saved to config.json and
/// applied to the conversion pipeline immediately (the next print job uses the new values).
/// </summary>
internal sealed class SettingsForm : Form
{
    public const string DefaultOutputDisplay = @"文档\Photo PDF Print";

    private static readonly Color PageBg = Color.FromArgb(243, 245, 249);
    private static readonly Color CardBorder = Color.FromArgb(228, 231, 238);
    private static readonly Color TextMain = Color.FromArgb(31, 41, 55);
    private static readonly Color TextSub = Color.FromArgb(107, 114, 128);
    private static readonly Color Accent = Color.FromArgb(47, 107, 255);
    private static readonly Color AccentDark = Color.FromArgb(36, 88, 214);
    private static readonly Color Success = Color.FromArgb(21, 128, 61);
    private static readonly Color Danger = Color.FromArgb(220, 38, 38);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForSystem();

    /// <summary>
    /// The window is laid out in 96-DPI ("logical") units and scaled once at construction time.
    /// (WinForms' built-in AutoScaleMode proved unreliable for code-built PerMonitorV2 forms.)
    /// </summary>
    private static readonly float DpiScale = DetectDpiScale();

    private static float DetectDpiScale()
    {
        try
        {
            uint dpi = GetDpiForSystem();
            if (dpi >= 72 && dpi <= 480) return dpi / 96f;
        }
        catch
        {
            // pre Windows 10 1607 - keep 1.0
        }
        return 1f;
    }

    private const int LogicalWidth = 600;
    private const int LogicalHeight = 644;

    private readonly Func<AppConfig, string?> _onSave;
    private readonly Action _openOutput;
    private readonly Action _openLogs;
    private readonly Func<SettingsStatus> _getStatus;

    private readonly NumericUpDown _dpiBox = new();
    private readonly TrackBar _qualitySlider = new();
    private readonly Label _qualityValue = new();
    private readonly Label _dpiHint = new();
    private readonly TextBox _outputBox = new();
    private readonly Label _statusLine = new();
    private readonly Label _savedLine = new();
    private readonly Label _message = new();
    private readonly Button _saveButton = new();

    private static Font UiFont(float size, FontStyle style = FontStyle.Regular) =>
        new("Microsoft YaHei UI", size, style, GraphicsUnit.Point);

    public SettingsForm(Icon icon, AppConfig current, Func<AppConfig, string?> onSave, Action openOutput, Action openLogs, Func<SettingsStatus> getStatus)
    {
        _onSave = onSave;
        _openOutput = openOutput;
        _openLogs = openLogs;
        _getStatus = getStatus;

        // ---- form shell ----
        Text = "Photo PDF Print 设置";
        Icon = icon;
        Font = UiFont(9F);
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(LogicalWidth, LogicalHeight);
        BackColor = Color.White;
        KeyPreview = true;
        DoubleBuffered = true;
        SuspendLayout();

        var header = new HeaderPanel { Dock = DockStyle.Top, Height = 92 };
        var footer = new FooterPanel { Dock = DockStyle.Bottom, Height = 74 };
        var body = new Panel { Dock = DockStyle.Fill, BackColor = PageBg };

        Controls.Add(body);
        Controls.Add(footer);
        Controls.Add(header);

        // ---- body: print quality ----
        body.Controls.Add(MakeSectionLabel("打印质量", 27, 12));

        var qualityCard = new CardPanel { Location = new Point(24, 38), Size = new Size(552, 172) };
        body.Controls.Add(qualityCard);

        qualityCard.Controls.Add(MakeLabel("分辨率（DPI）", 22, 18, 9.5F, FontStyle.Bold, TextMain, qualityCard.BackColor));

        _dpiBox.Minimum = AppConfig.MinDpi;
        _dpiBox.Maximum = AppConfig.MaxDpi;
        _dpiBox.Increment = 10;
        _dpiBox.Font = UiFont(10F);
        _dpiBox.BorderStyle = BorderStyle.FixedSingle;
        _dpiBox.TextAlign = HorizontalAlignment.Right;
        _dpiBox.Location = new Point(190, 14);
        _dpiBox.Width = 92;
        _dpiBox.Value = Math.Clamp(current.Dpi, AppConfig.MinDpi, AppConfig.MaxDpi);
        _dpiBox.ValueChanged += (_, _) => UpdateDpiHint();
        qualityCard.Controls.Add(_dpiBox);

        qualityCard.Controls.Add(MakeLabel("DPI", 290, 19, 9F, FontStyle.Regular, TextSub, qualityCard.BackColor));
        qualityCard.Controls.Add(MakeLabel("常用：150 / 200 / 300 / 600", 352, 19, 8.5F, FontStyle.Regular, TextSub, qualityCard.BackColor));

        _dpiHint.Location = new Point(22, 50);
        _dpiHint.AutoSize = true;
        _dpiHint.Font = UiFont(8.5F);
        _dpiHint.ForeColor = TextSub;
        _dpiHint.BackColor = qualityCard.BackColor;
        qualityCard.Controls.Add(_dpiHint);

        qualityCard.Controls.Add(new Panel { Location = new Point(22, 82), Size = new Size(508, 1), BackColor = Color.FromArgb(237, 240, 244) });

        qualityCard.Controls.Add(MakeLabel("JPEG 质量", 22, 100, 9.5F, FontStyle.Bold, TextMain, qualityCard.BackColor));

        _qualitySlider.Minimum = AppConfig.MinQuality;
        _qualitySlider.Maximum = AppConfig.MaxQuality;
        _qualitySlider.Value = Math.Clamp(current.JpegQuality, AppConfig.MinQuality, AppConfig.MaxQuality);
        _qualitySlider.TickStyle = TickStyle.None;
        _qualitySlider.SmallChange = 1;
        _qualitySlider.LargeChange = 5;
        _qualitySlider.AutoSize = false;
        _qualitySlider.Location = new Point(180, 92);
        _qualitySlider.Size = new Size(266, 34);
        _qualitySlider.ValueChanged += (_, _) => UpdateQualityLabel();
        qualityCard.Controls.Add(_qualitySlider);

        _qualityValue.Location = new Point(458, 97);
        _qualityValue.Size = new Size(46, 26);
        _qualityValue.Font = UiFont(12F, FontStyle.Bold);
        _qualityValue.ForeColor = Accent;
        _qualityValue.TextAlign = ContentAlignment.MiddleLeft;
        _qualityValue.BackColor = qualityCard.BackColor;
        qualityCard.Controls.Add(_qualityValue);

        qualityCard.Controls.Add(MakeLabel("/ 100", 504, 102, 8.5F, FontStyle.Regular, TextSub, qualityCard.BackColor));

        var qualityHint = MakeLabel("数值越高细节越清晰、文件越大；建议 85–92。", 22, 136, 8.5F, FontStyle.Regular, TextSub, qualityCard.BackColor);
        qualityCard.Controls.Add(qualityHint);

        // ---- body: output folder ----
        body.Controls.Add(MakeSectionLabel("输出位置", 27, 224));

        var outputCard = new CardPanel { Location = new Point(24, 250), Size = new Size(552, 100) };
        body.Controls.Add(outputCard);

        _outputBox.Location = new Point(22, 17);
        _outputBox.Size = new Size(406, 27);
        _outputBox.Font = UiFont(9.5F);
        _outputBox.BorderStyle = BorderStyle.FixedSingle;
        _outputBox.Text = string.IsNullOrWhiteSpace(current.OutputDir) ? DefaultOutputDisplay : current.OutputDir;
        _outputBox.TextChanged += (_, _) => ClearMessage();
        outputCard.Controls.Add(_outputBox);

        var browse = MakeButton("浏览…", 442, 15, 88, 30, Color.FromArgb(238, 243, 255), Accent, Color.FromArgb(198, 212, 255), FontStyle.Regular);
        browse.Click += (_, _) => BrowseOutputFolder();
        outputCard.Controls.Add(browse);

        var outputHint = MakeLabel("默认保存在“文档\\Photo PDF Print”；选择其他文件夹即改为自定义位置，留空则恢复默认。", 22, 60, 8.5F, FontStyle.Regular, TextSub, outputCard.BackColor);
        outputCard.Controls.Add(outputHint);

        // ---- body: status card ----
        var statusCard = new CardPanel { Location = new Point(24, 364), Size = new Size(552, 84), BackColor = Color.FromArgb(245, 248, 255), BorderColor = Color.FromArgb(214, 226, 255) };
        body.Controls.Add(statusCard);

        _statusLine.Location = new Point(24, 13);
        _statusLine.AutoSize = true;
        _statusLine.Font = UiFont(9.5F, FontStyle.Bold);
        _statusLine.BackColor = statusCard.BackColor;
        statusCard.Controls.Add(_statusLine);

        _savedLine.Location = new Point(24, 45);
        _savedLine.Size = new Size(504, 20);
        _savedLine.AutoEllipsis = true;
        _savedLine.Font = UiFont(8.5F);
        _savedLine.ForeColor = TextSub;
        _savedLine.BackColor = statusCard.BackColor;
        statusCard.Controls.Add(_savedLine);

        // ---- footer ----
        footer.Controls.Add(MakeLink("打开输出文件夹", 24, 14, () => { ClearMessage(); _openOutput(); }));
        footer.Controls.Add(MakeLink("查看日志", 150, 14, _openLogs));
        var reset = MakeLink("恢复默认", 232, 14, RestoreDefaults);
        footer.Controls.Add(reset);

        _message.Location = new Point(24, 42);
        _message.Size = new Size(392, 20);
        _message.AutoEllipsis = true;
        _message.Font = UiFont(8.5F);
        _message.ForeColor = TextSub;
        _message.BackColor = footer.BackColor;
        footer.Controls.Add(_message);

        var close = MakeButton("关闭", 334, 16, 94, 38, Color.White, TextMain, Color.FromArgb(209, 213, 219), FontStyle.Regular);
        close.Click += (_, _) => Close();
        footer.Controls.Add(close);

        _saveButton.Text = "保存并应用";
        _saveButton.Location = new Point(440, 16);
        _saveButton.Size = new Size(136, 38);
        _saveButton.FlatStyle = FlatStyle.Flat;
        _saveButton.UseVisualStyleBackColor = false;
        _saveButton.FlatAppearance.BorderSize = 0;
        _saveButton.BackColor = Accent;
        _saveButton.ForeColor = Color.White;
        _saveButton.Font = UiFont(9.5F, FontStyle.Bold);
        _saveButton.Cursor = Cursors.Hand;
        _saveButton.FlatAppearance.MouseOverBackColor = AccentDark;
        _saveButton.FlatAppearance.MouseDownBackColor = AccentDark;
        _saveButton.Click += (_, _) => SaveAndApply();
        footer.Controls.Add(_saveButton);

        UpdateDpiHint();
        UpdateQualityLabel();
        RefreshStatus();
        ApplyDpiScale();
        ResumeLayout(true);
    }

    private void ApplyDpiScale()
    {
        float f = DpiScale;
        if (Math.Abs(f - 1f) < 0.01f) return;
        ClientSize = new Size((int)Math.Round(ClientSize.Width * f), (int)Math.Round(ClientSize.Height * f));
        ScaleChildrenRecursive(this, f);
    }

    private static void ScaleChildrenRecursive(Control parent, float f)
    {
        foreach (Control c in parent.Controls)
        {
            c.Location = new Point((int)Math.Round(c.Location.X * f), (int)Math.Round(c.Location.Y * f));
            c.Size = new Size((int)Math.Round(c.Size.Width * f), (int)Math.Round(c.Size.Height * f));
            ScaleChildrenRecursive(c, f);
        }
    }

    // ---------- helpers ----------

    private static Label MakeSectionLabel(string text, int x, int y) => new()
    {
        Text = text,
        Location = new Point(x, y),
        AutoSize = true,
        Font = UiFont(10.5F, FontStyle.Bold),
        ForeColor = TextMain,
        BackColor = PageBg,
    };

    private static Label MakeLabel(string text, int x, int y, float size, FontStyle style, Color fore, Color back) => new()
    {
        Text = text,
        Location = new Point(x, y),
        AutoSize = true,
        Font = UiFont(size, style),
        ForeColor = fore,
        BackColor = back,
    };

    private static LinkLabel MakeLink(string text, int x, int y, Action onClick)
    {
        var link = new LinkLabel
        {
            Text = text,
            Location = new Point(x, y),
            AutoSize = true,
            Font = UiFont(9F),
            LinkColor = Accent,
            ActiveLinkColor = AccentDark,
            VisitedLinkColor = Accent,
            LinkBehavior = LinkBehavior.HoverUnderline,
            BackColor = Color.White,
        };
        link.LinkClicked += (_, _) => onClick();
        // Code-created LinkLabels have an empty LinkArea by default, which makes them non-clickable.
        link.LinkArea = new LinkArea(0, text.Length);
        return link;
    }

    private static Button MakeButton(string text, int x, int y, int w, int h, Color back, Color fore, Color border, FontStyle style)
    {
        var b = new Button
        {
            Text = text,
            Location = new Point(x, y),
            Size = new Size(w, h),
            FlatStyle = FlatStyle.Flat,
            UseVisualStyleBackColor = false,
            BackColor = back,
            ForeColor = fore,
            Font = UiFont(9F, style),
            Cursor = Cursors.Hand,
        };
        b.FlatAppearance.BorderColor = border;
        b.FlatAppearance.BorderSize = 1;
        b.FlatAppearance.MouseOverBackColor = Color.FromArgb(Math.Max(0, back.R - 8), Math.Max(0, back.G - 8), Math.Max(0, back.B - 4));
        b.FlatAppearance.MouseDownBackColor = Color.FromArgb(Math.Max(0, back.R - 16), Math.Max(0, back.G - 16), Math.Max(0, back.B - 8));
        return b;
    }

    private void UpdateDpiHint()
    {
        int dpi = (int)_dpiBox.Value;
        int w = (int)Math.Round(210.0 / 25.4 * dpi);
        int h = (int)Math.Round(297.0 / 25.4 * dpi);
        _dpiHint.Text = $"当前 {dpi} DPI：A4 页面约 {w} × {h} 像素；数值越高越清晰，文件也越大。";
    }

    private void UpdateQualityLabel()
    {
        _qualityValue.Text = _qualitySlider.Value.ToString();
    }

    private void ClearMessage()
    {
        if (_message.Text.Length > 0 && _message.ForeColor != Success)
        {
            _message.Text = "";
        }
    }

    private void BrowseOutputFolder()
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "选择图片版 PDF 的保存文件夹",
            ShowNewFolderButton = true,
            UseDescriptionForTitle = true,
        };
        try
        {
            string current = _outputBox.Text.Trim();
            if (string.IsNullOrEmpty(current) || string.Equals(current, DefaultOutputDisplay, StringComparison.OrdinalIgnoreCase))
                dialog.SelectedPath = AppPaths.DefaultOutputDir;
            else if (Directory.Exists(Environment.ExpandEnvironmentVariables(current)))
                dialog.SelectedPath = Environment.ExpandEnvironmentVariables(current);
            else
                dialog.SelectedPath = AppPaths.DefaultOutputDir;
        }
        catch
        {
            dialog.SelectedPath = AppPaths.DefaultOutputDir;
        }

        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            _outputBox.Text = dialog.SelectedPath;
            ClearMessage();
        }
    }

    private void RestoreDefaults()
    {
        _dpiBox.Value = AppConfig.DefaultDpi;
        _qualitySlider.Value = AppConfig.DefaultQuality;
        _outputBox.Text = DefaultOutputDisplay;
        ShowMessage("已恢复默认值，点击“保存并应用”后生效。", TextSub);
    }

    private void SaveAndApply()
    {
        int dpi = (int)_dpiBox.Value;
        int quality = _qualitySlider.Value;

        string text = _outputBox.Text.Trim();
        string outputDir = "";
        if (!string.IsNullOrEmpty(text) && !string.Equals(text, DefaultOutputDisplay, StringComparison.OrdinalIgnoreCase))
        {
            string expanded;
            try
            {
                expanded = Environment.ExpandEnvironmentVariables(text);
            }
            catch
            {
                expanded = text;
            }

            if (!Path.IsPathRooted(expanded))
            {
                ShowMessage("请输入完整的文件夹路径（例如 D:\\PDF），或点击“浏览…”选择。", Danger);
                _outputBox.Focus();
                return;
            }

            try
            {
                Directory.CreateDirectory(expanded);
                outputDir = Path.GetFullPath(expanded);
            }
            catch (Exception ex)
            {
                ShowMessage("无法使用该输出文件夹：" + ex.Message, Danger);
                _outputBox.Focus();
                return;
            }
        }

        var cfg = new AppConfig { Dpi = dpi, JpegQuality = quality, OutputDir = outputDir }.Normalize();
        string? error = _onSave(cfg);
        if (error != null)
        {
            ShowMessage(error, Danger);
            return;
        }

        _outputBox.Text = string.IsNullOrEmpty(cfg.OutputDir) ? DefaultOutputDisplay : cfg.OutputDir;
        ShowMessage("✓ 已保存并生效，下一个打印任务将使用新参数。", Success);
        RefreshStatus();
    }

    private void ShowMessage(string text, Color color)
    {
        _message.ForeColor = color;
        _message.Text = text;
    }

    public void RefreshStatus()
    {
        try
        {
            SettingsStatus status = _getStatus();
            if (status.PrinterInstalled)
            {
                _statusLine.Text = "● 打印机已安装：Photo PDF Print";
                _statusLine.ForeColor = Color.FromArgb(21, 128, 61);
            }
            else
            {
                _statusLine.Text = "● 未检测到打印机 Photo PDF Print，请重新运行安装程序";
                _statusLine.ForeColor = Danger;
            }
            _savedLine.Text = string.IsNullOrEmpty(status.LastSaved) ? "最近保存：暂无记录" : "最近保存：" + status.LastSaved;
        }
        catch
        {
            // status is cosmetic only
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Escape) Close();
    }

    // ---------- custom painted parts ----------

    private sealed class HeaderPanel : Panel
    {
        public HeaderPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Accent;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            float f = DpiScale;
            float w = ClientSize.Width / f;

            using (var gradient = new LinearGradientBrush(new RectangleF(0, 0, ClientSize.Width + 1, ClientSize.Height + 1),
                       Color.FromArgb(47, 123, 255), Color.FromArgb(122, 60, 255), 18f))
            {
                g.FillRectangle(gradient, 0, 0, ClientSize.Width, ClientSize.Height);
            }

            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var glow = new SolidBrush(Color.FromArgb(22, 255, 255, 255)))
            {
                g.FillEllipse(glow, (w - 150) * f, -72 * f, 220 * f, 220 * f);
                g.FillEllipse(glow, (w - 62) * f, 34 * f, 118 * f, 118 * f);
            }

            // white badge + logo
            using (var badge = new SolidBrush(Color.FromArgb(242, 255, 255, 255)))
            {
                g.FillEllipse(badge, 20 * f, 16 * f, 60 * f, 60 * f);
            }
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            using (Bitmap logo = TrayIconFactory.CreateBitmap(64))
            {
                g.DrawImage(logo, new RectangleF(29 * f, 25 * f, 42 * f, 42 * f));
            }

            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            using (var titleFont = new Font("Microsoft YaHei UI", 18F, FontStyle.Bold, GraphicsUnit.Point))
            using (var subFont = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Regular, GraphicsUnit.Point))
            using (var subBrush = new SolidBrush(Color.FromArgb(228, 235, 255)))
            using (var titleBrush = new SolidBrush(Color.White))
            using (var format = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center })
            {
                g.DrawString("Photo PDF Print", titleFont, titleBrush, new RectangleF(94 * f, 14 * f, 380 * f, 36 * f), format);
                g.DrawString("图片版 PDF 虚拟打印机  ·  设置", subFont, subBrush, new RectangleF(97 * f, 51 * f, 380 * f, 24 * f), format);
            }
        }
    }

    private sealed class FooterPanel : Panel
    {
        public FooterPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Color.White;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            using var pen = new Pen(Color.FromArgb(228, 231, 238), 1f);
            e.Graphics.DrawLine(pen, 0, 0, Width, 0);
        }
    }

    private sealed class CardPanel : Panel
    {
        public Color BorderColor { get; set; } = CardBorder;
        public int Radius { get; set; } = 10;

        public CardPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Color.White;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using GraphicsPath path = RoundedRect(rect, Radius * DpiScale);
            using var fill = new SolidBrush(BackColor);
            g.FillPath(fill, path);
            using var pen = new Pen(BorderColor, 1f);
            g.DrawPath(pen, path);
        }

        private static GraphicsPath RoundedRect(RectangleF r, float radius)
        {
            var path = new GraphicsPath();
            float d = radius * 2f;
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
