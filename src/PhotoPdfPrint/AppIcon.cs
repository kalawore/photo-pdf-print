using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace PhotoPdfPrint;

/// <summary>Draws the application logo at runtime (tray balloon, window hero image, taskbar icon).</summary>
internal static class AppIcon
{
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr hObject);

    public static Bitmap CreateBitmap(int size = 32)
    {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using Graphics g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.Clear(Color.Transparent);
        g.ScaleTransform(size / 32f, size / 32f);

        using var bgPath = RoundedRect(new RectangleF(1f, 1f, 30f, 30f), 7f);
        using var bgBrush = new LinearGradientBrush(new RectangleF(0, 0, 32, 32),
            Color.FromArgb(47, 123, 255), Color.FromArgb(122, 60, 255), 45f);
        g.FillPath(bgBrush, bgPath);

        using var white = new SolidBrush(Color.White);
        g.FillEllipse(white, 20f, 7f, 5.5f, 5.5f);
        var mountain = new[]
        {
            new PointF(6.5f, 24.5f), new PointF(12.5f, 15.5f), new PointF(17.2f, 20.8f),
            new PointF(20.8f, 16.5f), new PointF(26f, 24.5f),
        };
        g.FillPolygon(white, mountain);
        return bmp;
    }

    public static Icon Create()
    {
        using Bitmap bmp = CreateBitmap(32);
        IntPtr hIcon = bmp.GetHicon();
        try
        {
            using var temp = Icon.FromHandle(hIcon);
            return (Icon)temp.Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    /// <summary>Creates a frozen WPF bitmap source for XAML images.</summary>
    public static System.Windows.Media.Imaging.BitmapSource CreateBitmapSource(int size)
    {
        using Bitmap bmp = CreateBitmap(size);
        IntPtr hBitmap = bmp.GetHbitmap();
        try
        {
            var source = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(
                hBitmap, IntPtr.Zero, System.Windows.Int32Rect.Empty,
                System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();
            return source;
        }
        finally
        {
            DeleteObject(hBitmap);
        }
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
