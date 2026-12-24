using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace PhotoPdfPrintSetup;

/// <summary>WinUI-like light/dark palette + Mica backdrop for the installer window.</summary>
internal static class InstallerTheme
{
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [StructLayout(LayoutKind.Sequential)]
    private struct Margins
    {
        public int Left, Right, Top, Bottom;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref Margins margins);

    public static bool Light { get; private set; } = true;
    public static bool UseMica { get; private set; }

    public static void Init(ResourceDictionary res)
    {
        Light = ReadDword(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) != 0;
        bool transparency = ReadDword(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 1) != 0;
        UseMica = Environment.OSVersion.Version.Build >= 22621 && transparency;

        int accentRaw = ReadDword(@"Software\Microsoft\Windows\DWM", "AccentColor", unchecked((int)0xFFD77800));
        byte ar = (byte)(accentRaw & 0xFF), ag = (byte)((accentRaw >> 8) & 0xFF), ab = (byte)((accentRaw >> 16) & 0xFF);
        Color accent = (ar == 0 && ag == 0 && ab == 0) ? Color.FromRgb(0x00, 0x78, 0xD7) : Color.FromRgb(ar, ag, ab);

        Color page = Light ? Color.FromRgb(0xF3, 0xF3, 0xF3) : Color.FromRgb(0x20, 0x20, 0x20);
        Color textPrimary = Light ? Color.FromRgb(0x1A, 0x1A, 0x1A) : Colors.White;
        Color textSecondary = Light ? Color.FromRgb(0x5F, 0x5F, 0x5F) : Color.FromRgb(0xC8, 0xC8, 0xC8);
        Color card = Light ? Color.FromArgb(0xB3, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0xCC, 0x2B, 0x2B, 0x2B);
        Color stroke = Light ? Color.FromArgb(0x0F, 0, 0, 0) : Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF);
        Color controlFill = Light ? Color.FromArgb(0xB3, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF);
        Color controlHover = Light ? Color.FromArgb(0x14, 0, 0, 0) : Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF);
        Color controlPressed = Light ? Color.FromArgb(0x0A, 0, 0, 0) : Color.FromArgb(0x0D, 0xFF, 0xFF, 0xFF);
        Color titleHover = Light ? Color.FromArgb(0x0A, 0, 0, 0) : Color.FromArgb(0x15, 0xFF, 0xFF, 0xFF);

        void Put(string key, Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            res["Brush." + key] = b;
        }

        Put("Bg", UseMica ? Colors.Transparent : page);
        Put("TextPrimary", textPrimary);
        Put("TextSecondary", textSecondary);
        Put("Card", card);
        Put("Stroke", stroke);
        Put("ControlFill", controlFill);
        Put("ControlHover", controlHover);
        Put("ControlPressed", controlPressed);
        Put("Accent", accent);
        Put("AccentHover", Light ? Darken(accent, 0.10) : Lighten(accent, 0.10));
        Put("AccentPressed", Darken(accent, 0.18));
        Put("OnAccent", Colors.White);
        Put("Success", Light ? Color.FromRgb(0x0F, 0x7B, 0x0F) : Color.FromRgb(0x6C, 0xCB, 0x5F));
        Put("Danger", Light ? Color.FromRgb(0xC4, 0x2B, 0x1C) : Color.FromRgb(0xFF, 0x6B, 0x6B));
        Put("ErrorBg", Light ? Color.FromRgb(0xFD, 0xE7, 0xE9) : Color.FromRgb(0x44, 0x27, 0x26));
        Put("ErrorStroke", Light ? Color.FromRgb(0xF1, 0xA7, 0xAD) : Color.FromRgb(0x7A, 0x35, 0x33));
        Put("ErrorText", Light ? Color.FromRgb(0xA4, 0x26, 0x2C) : Color.FromRgb(0xFF, 0xB3, 0xB3));
        Put("InfoBg", Light ? Color.FromArgb(0xE6, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0xE6, 0x2B, 0x2B, 0x2B));
        Put("InfoStroke", stroke);
        Put("TitleHover", titleHover);
        Put("CloseHover", Color.FromRgb(0xC4, 0x2B, 0x1C));
        Put("ClosePressed", Color.FromRgb(0xB3, 0x27, 0x1E));
    }

    public static void ApplyBackdrop(Window window)
    {
        IntPtr hwnd = new System.Windows.Interop.WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;

        int corner = 2;
        try { DwmSetWindowAttribute(hwnd, 33, ref corner, sizeof(int)); } catch { /* ignore */ }
        int dark = Light ? 0 : 1;
        try { DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int)); } catch { /* ignore */ }

        if (UseMica)
        {
            if (PresentationSource.FromVisual(window) is System.Windows.Interop.HwndSource source && source.CompositionTarget != null)
                source.CompositionTarget.BackgroundColor = Colors.Transparent;
            var margins = new Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 };
            try { DwmExtendFrameIntoClientArea(hwnd, ref margins); } catch { /* ignore */ }
            int backdrop = 2;
            try { DwmSetWindowAttribute(hwnd, 38, ref backdrop, sizeof(int)); } catch { /* ignore */ }
        }
    }

    private static int ReadDword(string subKey, string name, int fallback)
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(subKey);
            object? value = key?.GetValue(name);
            if (value is int i) return i;
        }
        catch
        {
            // ignore
        }
        return fallback;
    }

    private static Color Darken(Color c, double amount)
    {
        double f = 1.0 - amount;
        return Color.FromRgb((byte)Math.Round(c.R * f), (byte)Math.Round(c.G * f), (byte)Math.Round(c.B * f));
    }

    private static Color Lighten(Color c, double amount) => Color.FromRgb(
        (byte)Math.Round(c.R + (255 - c.R) * amount),
        (byte)Math.Round(c.G + (255 - c.G) * amount),
        (byte)Math.Round(c.B + (255 - c.B) * amount));
}
