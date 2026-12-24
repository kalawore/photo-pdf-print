using System.Globalization;
using System.Text;

namespace PhotoPdfPrint;

/// <summary>
/// Writes a PDF where every page consists of a single JPEG image (DCTDecode) covering the whole page.
/// The resulting document contains no fonts and no selectable text.
/// </summary>
internal static class PdfImageWriter
{
    public sealed record PageImage(byte[] Jpeg, int PixelWidth, int PixelHeight);

    public static void Write(string path, IReadOnlyList<PageImage> pages, double dpi, string? title)
    {
        if (pages.Count == 0) throw new ArgumentException("A PDF needs at least one page.", nameof(pages));
        var inv = CultureInfo.InvariantCulture;

        int pageCount = pages.Count;
        int infoId = 3 + pageCount * 3;
        int totalObjects = infoId;

        var offsets = new long[totalObjects + 1];

        using var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16);
        using var bw = new BinaryWriter(fs, Encoding.ASCII, leaveOpen: false);

        void Ascii(string s) => bw.Write(Encoding.ASCII.GetBytes(s));
        void BeginObj(int id)
        {
            offsets[id] = fs.Position;
            Ascii($"{id} 0 obj\n");
        }
        void EndObj() => Ascii("\nendobj\n");

        // Header + binary comment
        Ascii("%PDF-1.4\n");
        bw.Write(new byte[] { 0x25, 0xE2, 0xE3, 0xCF, 0xD3, 0x0A });

        // 1: Catalog
        BeginObj(1);
        Ascii("<< /Type /Catalog /Pages 2 0 R >>");
        EndObj();

        // 2: Pages
        BeginObj(2);
        var kids = new StringBuilder();
        for (int i = 0; i < pageCount; i++) kids.Append(inv, $"{3 + i * 3} 0 R ");
        Ascii($"<< /Type /Pages /Kids [{kids.ToString().Trim()}] /Count {pageCount} >>");
        EndObj();

        // Pages
        for (int i = 0; i < pageCount; i++)
        {
            var img = pages[i];
            int pageId = 3 + i * 3;
            int contentId = pageId + 1;
            int imageId = pageId + 2;

            double wPt = img.PixelWidth * 72.0 / dpi;
            double hPt = img.PixelHeight * 72.0 / dpi;

            BeginObj(pageId);
            Ascii(string.Format(inv,
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {0:0.###} {1:0.###}] /Resources << /ProcSet [/PDF /ImageC] /XObject << /Im0 {2} 0 R >> >> /Contents {3} 0 R >>",
                wPt, hPt, imageId, contentId));
            EndObj();

            // Content stream: draw image to fill the whole page
            string content = string.Format(inv, "q {0:0.###} 0 0 {1:0.###} 0 0 cm /Im0 Do Q\n", wPt, hPt);
            byte[] contentBytes = Encoding.ASCII.GetBytes(content);
            BeginObj(contentId);
            Ascii($"<< /Length {contentBytes.Length} >>\nstream\n");
            bw.Write(contentBytes);
            Ascii("endstream");
            EndObj();

            // Image XObject (JPEG)
            BeginObj(imageId);
            Ascii(string.Format(inv,
                "<< /Type /XObject /Subtype /Image /Width {0} /Height {1} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length {2} >>\nstream\n",
                img.PixelWidth, img.PixelHeight, img.Jpeg.Length));
            bw.Write(img.Jpeg);
            Ascii("\nendstream");
            EndObj();
        }

        // Info dictionary
        BeginObj(infoId);
        var info = new StringBuilder();
        info.Append("<< ");
        if (!string.IsNullOrWhiteSpace(title))
            info.Append("/Title ").Append(EncodePdfString(title!)).Append(' ');
        info.Append("/Producer (Photo PDF Print) /Creator (Photo PDF Print) ");
        info.Append("/CreationDate (").Append(FormatPdfDate(DateTimeOffset.Now)).Append(") >>");
        Ascii(info.ToString());
        EndObj();

        // xref table
        long xrefPos = fs.Position;
        Ascii($"xref\n0 {totalObjects + 1}\n");
        Ascii("0000000000 65535 f \n");
        for (int id = 1; id <= totalObjects; id++)
            Ascii(string.Format(inv, "{0:0000000000} 00000 n \n", offsets[id]));

        Ascii($"trailer\n<< /Size {totalObjects + 1} /Root 1 0 R /Info {infoId} 0 R >>\nstartxref\n{xrefPos}\n%%EOF\n");
        bw.Flush();
        fs.Flush(true);
    }

    /// <summary>Always encodes as a UTF-16BE hex string so any Unicode title is preserved safely.</summary>
    private static string EncodePdfString(string text)
    {
        byte[] bytes = Encoding.BigEndianUnicode.GetBytes(text);
        var sb = new StringBuilder(bytes.Length * 2 + 4);
        sb.Append("<FEFF");
        foreach (byte b in bytes) sb.Append(b.ToString("X2", CultureInfo.InvariantCulture));
        sb.Append('>');
        return sb.ToString();
    }

    private static string FormatPdfDate(DateTimeOffset now)
    {
        TimeSpan off = now.Offset;
        char sign = off < TimeSpan.Zero ? '-' : '+';
        int hh = Math.Abs(off.Hours);
        int mm = Math.Abs(off.Minutes);
        return string.Format(CultureInfo.InvariantCulture, "D:{0:yyyyMMddHHmmss}{1}{2:00}'{3:00}'", now, sign, hh, mm);
    }
}
