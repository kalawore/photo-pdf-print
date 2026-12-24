using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using Windows.Data.Pdf;
using Windows.Graphics.Imaging;

namespace PhotoPdfPrint;

internal sealed record ConvertResult(string OutputPath, int Pages, long SizeBytes, double Seconds, string Title);

/// <summary>
/// Converts a vector PDF (produced by the Microsoft Print to PDF driver) into an image-only PDF:
/// every page is rasterized at the configured DPI, JPEG encoded and embedded as a full page picture.
/// </summary>
internal static class ImagePdfConverter
{
    private const int MaxPageDimension = 12000;

    public static async Task<ConvertResult> ConvertAsync(string inputPdf, AppConfig config)
    {
        var sw = Stopwatch.StartNew();
        string title = PdfTitleReader.TryReadTitle(inputPdf) ?? "";
        Logger.Info($"Converting '{inputPdf}' (title='{title}', size={new FileInfo(inputPdf).Length}, dpi={config.Dpi}, quality={config.JpegQuality})");

        var pages = new List<PdfImageWriter.PageImage>();
        double dpi = config.Dpi;

        using (var fs = new FileStream(inputPdf, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            PdfDocument doc = await PdfDocument.LoadFromStreamAsync(fs.AsRandomAccessStream());
            uint pageCount = doc.PageCount;
            if (pageCount == 0) throw new InvalidDataException("PDF 中没有可渲染的页面。");
            if (pageCount > 2000) throw new InvalidDataException($"页数过多（{pageCount} 页）。");

            // Windows.Data.Pdf rasterizes "DestinationWidth/Height" (specified in DIPs) with an internal
            // pixels-per-DIP factor that depends on the machine's display scaling. Probe it once with a
            // default render so we can request the exact physical pixel size we want.
            double rendererScale = 1.0;
            try
            {
                using PdfPage probePage = doc.GetPage(0);
                using var probeStream = new MemoryStream();
                await probePage.RenderToStreamAsync(probeStream.AsRandomAccessStream());
                var probe = ReadPngSize(probeStream.ToArray());
                if (probe.Width > 0 && probePage.Size.Width > 0)
                    rendererScale = probe.Width / probePage.Size.Width;
            }
            catch (Exception ex)
            {
                Logger.Warn("Renderer scale probe failed, assuming 1.0: " + ex.Message);
            }
            if (rendererScale < 0.25 || rendererScale > 8) rendererScale = 1.0;
            Logger.Info($"Renderer pixels-per-DIP: {rendererScale:0.0000}");

            for (uint i = 0; i < pageCount; i++)
            {
                using PdfPage page = doc.GetPage(i);
                double wDip = page.Size.Width;
                double hDip = page.Size.Height;
                if (wDip <= 0 || hDip <= 0 || double.IsNaN(wDip) || double.IsNaN(hDip))
                    throw new InvalidDataException($"第 {i + 1} 页尺寸无效。");

                double rawW = wDip * dpi / 96.0;
                double rawH = hDip * dpi / 96.0;
                double shrink = 1.0;
                if (Math.Max(rawW, rawH) > MaxPageDimension)
                    shrink = MaxPageDimension / Math.Max(rawW, rawH);
                int targetW = Math.Max(1, (int)Math.Round(rawW * shrink));
                int targetH = Math.Max(1, (int)Math.Round(rawH * shrink));

                // Destination size is expressed in DIPs for the renderer; convert from the pixels we want.
                uint destW = (uint)Math.Max(1, Math.Round(targetW / rendererScale));
                uint destH = (uint)Math.Max(1, Math.Round(targetH / rendererScale));

                byte[] pngBytes;
                using (var pngStream = new MemoryStream())
                {
                    var options = new PdfPageRenderOptions
                    {
                        DestinationWidth = destW,
                        DestinationHeight = destH,
                        BitmapEncoderId = BitmapEncoder.PngEncoderId,
                    };
                    await page.RenderToStreamAsync(pngStream.AsRandomAccessStream(), options);
                    pngBytes = pngStream.ToArray();
                }
                if (pngBytes.Length == 0) throw new InvalidDataException($"第 {i + 1} 页渲染失败（空图像）。");

                var (jpeg, pw, ph) = EncodeJpeg(pngBytes, targetW, targetH, config.JpegQuality);
                pages.Add(new PdfImageWriter.PageImage(jpeg, pw, ph));
            }
        }

        // Decide where to write: fixed folder, or next to the source document, or the default Documents folder.
        string cleanedTitle = SourceFileLocator.CleanTitle(title);
        string nameForFile = cleanedTitle;
        string ext = Path.GetExtension(nameForFile);
        if (!string.IsNullOrEmpty(ext) && SourceFileLocator.IsKnownDocumentExtension(ext))
            nameForFile = Path.GetFileNameWithoutExtension(nameForFile);
        string safeBase = SanitizeFileName(nameForFile);
        string primaryDir = OutputResolver.Resolve(title, config);
        bool fixedFolder = AppPaths.NormalizeFolder(config.OutputDir) != null;

        string? outputPath = TryWriteToDirectory(primaryDir, pages, dpi, title, safeBase);
        if (outputPath == null && !string.Equals(primaryDir, AppPaths.DefaultOutputDir, StringComparison.OrdinalIgnoreCase))
        {
            Logger.Warn($"Could not write to '{primaryDir}', falling back to '{AppPaths.DefaultOutputDir}'.");
            outputPath = TryWriteToDirectory(AppPaths.DefaultOutputDir, pages, dpi, title, safeBase);
        }
        if (outputPath == null)
            throw new IOException($"无法写入输出文件夹：{primaryDir}");

        string basis = fixedFolder ? "fixed-folder" : (string.Equals(Path.GetDirectoryName(outputPath), AppPaths.DefaultOutputDir, StringComparison.OrdinalIgnoreCase) ? "default-fallback" : "source-folder");
        Logger.Info($"Output folder decided: {Path.GetDirectoryName(outputPath)} ({basis})");

        long size = new FileInfo(outputPath).Length;
        sw.Stop();
        return new ConvertResult(outputPath, pages.Count, size, sw.Elapsed.TotalSeconds, title);
    }

    private static string? TryWriteToDirectory(string dir, List<PdfImageWriter.PageImage> pages, double dpi, string title, string safeBase)
    {
        string? tmpPath = null;
        try
        {
            Directory.CreateDirectory(dir);
            string outputPath = BuildUniquePath(dir, safeBase);
            tmpPath = outputPath + ".tmp";
            PdfImageWriter.Write(tmpPath, pages, dpi, title);
            File.Move(tmpPath, outputPath, overwrite: false);
            return outputPath;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Logger.Warn($"Write to '{dir}' failed: {ex.GetType().Name}: {ex.Message}");
            if (tmpPath != null) TryDelete(tmpPath);
            return null;
        }
    }

    private static (int Width, int Height) ReadPngSize(byte[] png)
    {
        if (png.Length >= 24 && png[0] == 0x89 && png[1] == 0x50 && png[2] == 0x4E && png[3] == 0x47)
        {
            int w = (png[16] << 24) | (png[17] << 16) | (png[18] << 8) | png[19];
            int h = (png[20] << 24) | (png[21] << 16) | (png[22] << 8) | png[23];
            return (w, h);
        }
        return (0, 0);
    }

    /// <summary>Converts the rendered PNG to JPEG, normalizing the bitmap to the exact target pixel size.</summary>
    private static (byte[] Jpeg, int Width, int Height) EncodeJpeg(byte[] pngBytes, int targetW, int targetH, int quality)
    {
        using var src = new MemoryStream(pngBytes, writable: false);
        using var original = new Bitmap(src);

        Bitmap toSave = original;
        Bitmap? normalized = null;
        try
        {
            if (original.Width != targetW || original.Height != targetH)
            {
                normalized = new Bitmap(targetW, targetH, PixelFormat.Format24bppRgb);
                using (Graphics g = Graphics.FromImage(normalized))
                {
                    g.Clear(Color.White);
                    g.CompositingQuality = CompositingQuality.HighQuality;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.SmoothingMode = SmoothingMode.HighQuality;
                    g.DrawImage(original, new Rectangle(0, 0, targetW, targetH));
                }
                toSave = normalized;
            }

            ImageCodecInfo? encoder = null;
            foreach (var e in ImageCodecInfo.GetImageEncoders())
            {
                if (e.FormatID == ImageFormat.Jpeg.Guid) { encoder = e; break; }
            }
            if (encoder == null) throw new InvalidOperationException("找不到 JPEG 编码器。");

            using var ms = new MemoryStream(pngBytes.Length / 2);
            using var parameters = new EncoderParameters(1);
            parameters.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, (long)Math.Clamp(quality, 30, 100));
            toSave.Save(ms, encoder, parameters);
            return (ms.ToArray(), targetW, targetH);
        }
        finally
        {
            normalized?.Dispose();
        }
    }

    internal static string SanitizeFileName(string? name)
    {
        var sb = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(name))
        {
            foreach (char ch in name.Trim())
            {
                if (ch < 32 || ch == 127) continue;
                if (ch == '\\' || ch == '/' || ch == ':' || ch == '*' || ch == '?' || ch == '"' ||
                    ch == '<' || ch == '>' || ch == '|' || Path.GetInvalidFileNameChars().Contains(ch))
                {
                    sb.Append(' ');
                    continue;
                }
                if (char.IsWhiteSpace(ch))
                {
                    sb.Append(' ');
                    continue;
                }
                sb.Append(ch);
            }
        }

        // collapse whitespace
        string s = System.Text.RegularExpressions.Regex.Replace(sb.ToString(), @"\s+", " ").Trim();
        s = s.TrimEnd('.', ' ');
        if (s.Length > 60) s = s[..60].Trim();
        s = s.Trim();
        if (s.Length == 0) return "未命名";
        // reserved device names
        string upper = s.ToUpperInvariant();
        string[] reserved = { "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9" };
        if (reserved.Contains(upper)) s = "doc_" + s;
        return s;
    }

    private static string BuildUniquePath(string dir, string baseName)
    {
        string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        string candidate = Path.Combine(dir, $"{baseName}_{stamp}.pdf");
        if (!File.Exists(candidate)) return candidate;
        for (int i = 2; i < 1000; i++)
        {
            candidate = Path.Combine(dir, $"{baseName}_{stamp}_{i}.pdf");
            if (!File.Exists(candidate)) return candidate;
        }
        return Path.Combine(dir, $"{baseName}_{stamp}_{Guid.NewGuid():N}.pdf");
    }

    internal static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { /* ignore */ }
    }
}
