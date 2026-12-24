using System.IO;
using System.Text;

namespace PhotoPdfPrint;

/// <summary>
/// Reads the /Title entry from a PDF's Info dictionary.
/// Microsoft Print to PDF embeds the print job's document name there as a UTF-16BE string.
/// </summary>
internal static class PdfTitleReader
{
    private static readonly byte[] TitlePattern = Encoding.ASCII.GetBytes("/Title");

    public static string? TryReadTitle(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            long length = fs.Length;
            if (length <= 0) return null;

            // Scan the whole file when it is reasonably small, otherwise head + tail (where Info usually lives).
            const long SmallLimit = 32L * 1024 * 1024;
            if (length <= SmallLimit)
                return ScanRange(fs, 0, length);

            return ScanRange(fs, 0, 8L * 1024 * 1024) ?? ScanRange(fs, Math.Max(0, length - 8L * 1024 * 1024), length);
        }
        catch
        {
            return null;
        }
    }

    private static string? ScanRange(FileStream fs, long start, long end)
    {
        const int Chunk = 256 * 1024;
        const int Overlap = 8 * 1024;
        var buffer = new byte[Chunk + Overlap];
        long pos = start;
        while (pos < end)
        {
            fs.Position = pos;
            int want = (int)Math.Min(buffer.Length, end - pos);
            int read = ReadFully(fs, buffer, want);
            if (read <= 0) break;

            int limit = read;
            int searchFrom = 0;
            while (searchFrom < limit)
            {
                int idx = buffer.AsSpan(searchFrom, limit - searchFrom).IndexOf(TitlePattern);
                if (idx < 0) break;
                int abs = idx;
                long absolutePos = pos + abs;
                string? title = ParseValueAfterKey(fs, absolutePos + TitlePattern.Length);
                if (!string.IsNullOrWhiteSpace(title)) return title!.Trim();
                searchFrom = idx + 1;
            }

            if (pos + read >= end) break;
            pos += read - Math.Min(Overlap, read / 2);
        }
        return null;
    }

    private static string? ParseValueAfterKey(FileStream fs, long posAfterKey)
    {
        fs.Position = posAfterKey;
        // Read up to 8 KB after the key: enough for whitespace + title string
        var buf = new byte[8192];
        int n = ReadFully(fs, buf, buf.Length);
        int i = 0;
        while (i < n && (buf[i] == (byte)' ' || buf[i] == (byte)'\t' || buf[i] == (byte)'\r' || buf[i] == (byte)'\n')) i++;
        if (i >= n) return null;

        if (buf[i] == (byte)'(')
        {
            var bytes = new List<byte>();
            int depth = 1;
            i++;
            while (i < n && depth > 0)
            {
                byte c = buf[i++];
                if (c == (byte)'\\')
                {
                    if (i >= n) break;
                    byte e = buf[i++];
                    switch (e)
                    {
                        case (byte)'n': bytes.Add(0x0A); break;
                        case (byte)'r': bytes.Add(0x0D); break;
                        case (byte)'t': bytes.Add(0x09); break;
                        case (byte)'b': bytes.Add(0x08); break;
                        case (byte)'f': bytes.Add(0x0C); break;
                        case (byte)'(': bytes.Add((byte)'('); break;
                        case (byte)')': bytes.Add((byte)')'); break;
                        case (byte)'\\': bytes.Add((byte)'\\'); break;
                        case (byte)'\r':
                            if (i < n && buf[i] == (byte)'\n') i++;
                            break;
                        case (byte)'\n':
                            break;
                        default:
                            if (e >= (byte)'0' && e <= (byte)'7')
                            {
                                int val = e - (byte)'0';
                                for (int k = 0; k < 2 && i < n && buf[i] >= (byte)'0' && buf[i] <= (byte)'7'; k++)
                                    val = val * 8 + (buf[i++] - (byte)'0');
                                bytes.Add((byte)(val & 0xFF));
                            }
                            else
                            {
                                bytes.Add(e);
                            }
                            break;
                    }
                }
                else if (c == (byte)'(')
                {
                    depth++;
                    bytes.Add(c);
                }
                else if (c == (byte)')')
                {
                    depth--;
                    if (depth > 0) bytes.Add(c);
                }
                else
                {
                    bytes.Add(c);
                }
            }
            return DecodePdfText(bytes);
        }

        if (buf[i] == (byte)'<')
        {
            i++;
            var bytes = new List<byte>();
            int hi = -1;
            while (i < n && buf[i] != (byte)'>')
            {
                int v = HexValue(buf[i++]);
                if (v < 0) continue;
                if (hi < 0) hi = v;
                else
                {
                    bytes.Add((byte)((hi << 4) | v));
                    hi = -1;
                }
            }
            return DecodePdfText(bytes);
        }

        return null;
    }

    private static string? DecodePdfText(List<byte> bytes)
    {
        if (bytes.Count == 0) return null;
        byte[] b = bytes.ToArray();
        string s;
        if (b.Length >= 2 && b[0] == 0xFE && b[1] == 0xFF)
            s = Encoding.BigEndianUnicode.GetString(b, 2, b.Length - 2);
        else if (b.Length >= 2 && b[0] == 0xFF && b[1] == 0xFE)
            s = Encoding.Unicode.GetString(b, 2, b.Length - 2);
        else
        {
            // PDFDocEncoding is close to Latin-1; fall back to UTF-8 when that looks valid.
            try
            {
                var strictUtf8 = new UTF8Encoding(false, true);
                s = strictUtf8.GetString(b);
            }
            catch
            {
                s = Encoding.Latin1.GetString(b);
            }
        }

        s = s.Replace("\0", "").Trim();
        return s.Length == 0 ? null : s;
    }

    private static int ReadFully(Stream s, byte[] buffer, int count)
    {
        int total = 0;
        while (total < count)
        {
            int r = s.Read(buffer, total, count - total);
            if (r <= 0) break;
            total += r;
        }
        return total;
    }

    private static int HexValue(byte c)
    {
        if (c >= (byte)'0' && c <= (byte)'9') return c - (byte)'0';
        if (c >= (byte)'a' && c <= (byte)'f') return c - (byte)'a' + 10;
        if (c >= (byte)'A' && c <= (byte)'F') return c - (byte)'A' + 10;
        return -1;
    }
}
