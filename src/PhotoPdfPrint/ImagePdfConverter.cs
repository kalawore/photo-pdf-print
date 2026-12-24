using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using Windows.Data.Pdf;
using Windows.Graphics.Imaging;

namespace PhotoPdfPrint;

/// <summary>
/// Rendered pages of one print job: every page is a JPEG image at the configured DPI. Nothing is written to
/// disk until <see cref="ImagePdfConverter.WritePdf"/> is called with the path the user picked in the save window.
/// </summary>
internal sealed record ConvertedDocument(string Title, double Dpi, List<PdfImageWriter.PageImage> Pages, long ApproxBytes, byte[] PreviewJpeg);

/// <summary>
/// Converts a vector PDF (produced by the Microsoft Print to PDF driver) into an image-only PDF:
/// every page is rasterized at the configured DPI, JPEG encoded and embedded as a full page picture.
/// </summary>
internal static class ImagePdfConverter
{
    private const int MaxPageDimension = 12000;

    /// <summary>Rasterizes every page of <paramref name="inputPdf"/> into JPEG images (held in memory only).</summary>
    public static async Task<ConvertedDocument> RenderAsync(
        string inputPdf, AppConfig config,
        IProgress<(int Done, int Total)>? progress = null,
        CancellationToken cancel = default)
    {
        var sw = Stopwatch.StartNew();
        string title = PdfTitleReader.TryReadTitle(inputPdf) ?? "";
        Logger.Info($"Rendering '{inputPdf}' (title='{title}', size={new FileInfo(inputPdf).Length}, dpi={config.Dpi}, quality={config.JpegQuality})");

        var pages = new List<PdfImageWriter.PageImage>();
        byte[]? preview = null;
        long approxBytes = 0;
        double dpi = config.Dpi;

        // FileShare.Delete: the job file may be deleted while a cancelled dialog still finishes rendering a page
        using (var fs = new FileStream(inputPdf, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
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
                cancel.ThrowIfCancellationRequested();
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
                approxBytes += jpeg.Length;
                preview ??= jpeg;
                progress?.Report(((int)(i + 1), (int)pageCount));
            }
        }

        sw.Stop();
        Logger.Info($"Rendered {pages.Count} page(s) in {sw.ElapsedMilliseconds} ms (approx {approxBytes} bytes)");
        return new ConvertedDocument(title, dpi, pages, approxBytes, preview ?? Array.Empty<byte>());
    }

    /// <summary>Writes the image-only PDF to the exact path chosen by the user (atomic: temp file, then replace).</summary>
    public static void WritePdf(ConvertedDocument doc, string outputPath)
    {
        if (doc.Pages.Count == 0) throw new InvalidDataException("PDF 中没有可写入的页面。");
        string? dir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        string tmp = outputPath + ".tmp";
        try
        {
            PdfImageWriter.Write(tmp, doc.Pages, doc.Dpi, doc.Title);
            File.Move(tmp, outputPath, overwrite: true);
        }
        catch
        {
            TryDelete(tmp);
            throw;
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

    internal static void TryDelete(string path)
    {
        for (int i = 0; i < 20; i++)
        {
            try
            {
                if (!File.Exists(path)) return;
                File.Delete(path);
                return;
            }
            catch (IOException) { Thread.Sleep(25); }
            catch (UnauthorizedAccessException) { Thread.Sleep(25); }
        }
    }
}
