using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace PhotoPdfPrint;

/// <summary>Draws the application / tray icon at runtime (no external .ico file required).</summary>
internal static class TrayIconFactory
{
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    /// <summary>Renders the app logo (rounded gradient tile with a white photo motif) at the given pixel size.</summary>
    public static Bitmap CreateBitmap(int size = 32)
    {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using Graphics g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);
        g.ScaleTransform(size / 32f, size / 32f);

        using var bgPath = RoundedRect(new RectangleF(1, 1, 30, 30), 7f);
        using var bgBrush = new LinearGradientBrush(new Rectangle(0, 0, 32, 32),
            Color.FromArgb(47, 123, 255), Color.FromArgb(122, 60, 255), 45f);
        g.FillPath(bgBrush, bgPath);

        // photo frame: sun + mountains
        using var whiteBrush = new SolidBrush(Color.White);
        g.FillEllipse(whiteBrush, 20f, 7f, 5.5f, 5.5f);
        var mountain = new[]
        {
            new PointF(6.5f, 24.5f), new PointF(12.5f, 15.5f), new PointF(17.2f, 20.8f),
            new PointF(20.8f, 16.5f), new PointF(26f, 24.5f),
        };
        g.FillPolygon(whiteBrush, mountain);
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
