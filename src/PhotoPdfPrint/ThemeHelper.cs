using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace PhotoPdfPrint;

/// <summary>
/// Windows 11 (WinUI) look &amp; feel helpers: system light/dark theme, accent colour, Mica backdrop and
/// rounded corners. All colours are exposed as "Brush.*" resources that the XAML consumes via DynamicResource.
/// </summary>
internal static class ThemeHelper
{
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [StructLayout(LayoutKind.Sequential)]
    private struct Margins
    {
        public int Left;
        public int Right;
        public int Top;
        public int Bottom;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref Margins margins);

    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaWindowCornerPreference = 33;
    private const int DwmwaSystemBackdropType = 38;

    public static bool IsLightTheme() => ReadDword(
        @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) != 0;

    public static bool TransparencyEnabled() => ReadDword(
        @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 1) != 0;

    public static bool MicaSupported => Environment.OSVersion.Version.Build >= 22621;

    public static bool UseMica => MicaSupported && TransparencyEnabled();

    public static Color GetAccentColor()
    {
        int v = ReadDword(@"Software\Microsoft\Windows\DWM", "AccentColor", unchecked((int)0xFFD77800));
        byte r = (byte)(v & 0xFF);
        byte g = (byte)((v >> 8) & 0xFF);
        byte b = (byte)((v >> 16) & 0xFF);
        if (r == 0 && g == 0 && b == 0) return Color.FromRgb(0x00, 0x78, 0xD7);
        return Color.FromRgb(r, g, b);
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
            // ignore and use fallback
        }
        return fallback;
    }

    public static void ApplyResources(ResourceDictionary res, bool light, Color accent)
    {
        Color Hex(uint rgb) => Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        Color Argb(uint argb) => Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);

        Color textPrimary, textSecondary, textTertiary, page, windowStroke, cardBg, cardStroke, divider;
        Color controlFill, controlStroke, controlHover, controlPressed;
        Color accentHover, accentPressed, accentText, accentSubtle, success, danger;
        Color successBg, successStroke, successText, errorBg, errorStroke, errorText, errorIcon;
        Color warningBg, warningStroke, warningText;
        Color sliderTrack, thumbOuter, thumbStroke, titleHover, pillSuccessBg, pillSuccessText, pillErrorBg, pillErrorText;

        if (light)
        {
            page = Hex(0xF3F3F3);
            windowStroke = Argb(0x14000000);
            textPrimary = Hex(0x1A1A1A);
            textSecondary = Hex(0x5F5F5F);
            textTertiary = Hex(0x8A8A8A);
            cardBg = Color.FromArgb(0xB3, 0xFF, 0xFF, 0xFF);
            cardStroke = Argb(0x0F000000);
            divider = Argb(0x0F000000);
            controlFill = Color.FromArgb(0xB3, 0xFF, 0xFF, 0xFF);
            controlStroke = Argb(0x19000000);
            controlHover = Argb(0x14000000);
            controlPressed = Argb(0x0A000000);
            accentHover = Darken(accent, 0.10);
            accentPressed = Darken(accent, 0.20);
            accentText = accent;
            accentSubtle = WithAlpha(accent, 0x1F);
            success = Hex(0x0F7B0F);
            danger = Hex(0xC42B1C);
            successBg = Hex(0xE6F4EA);
            successStroke = Hex(0x9FD89B);
            successText = Hex(0x0E6F0E);
            errorBg = Hex(0xFDE7E9);
            errorStroke = Hex(0xF1A7AD);
            errorText = Hex(0xA4262C);
            errorIcon = Hex(0xC42B1C);
            warningBg = Hex(0xFFF4CE);
            warningStroke = Hex(0xF0CE73);
            warningText = Hex(0x8A5300);
            sliderTrack = Argb(0x66000000);
            thumbOuter = Colors.White;
            thumbStroke = Argb(0x1F000000);
            titleHover = Argb(0x0A000000);
            pillSuccessBg = Hex(0xDFF6DD);
            pillSuccessText = Hex(0x0F7B0F);
            pillErrorBg = Hex(0xFDE7E9);
            pillErrorText = Hex(0xC42B1C);
        }
        else
        {
            page = Hex(0x202020);
            windowStroke = Argb(0x18FFFFFF);
            textPrimary = Colors.White;
            textSecondary = Hex(0xC8C8C8);
            textTertiary = Hex(0x9C9C9C);
            cardBg = Color.FromArgb(0xCC, 0x2B, 0x2B, 0x2B);
            cardStroke = Argb(0x1AFFFFFF);
            divider = Argb(0x15FFFFFF);
            controlFill = Argb(0x14FFFFFF);
            controlStroke = Argb(0x1FFFFFFF);
            controlHover = Argb(0x1AFFFFFF);
            controlPressed = Argb(0x0DFFFFFF);
            accentHover = Lighten(accent, 0.10);
            accentPressed = Darken(accent, 0.10);
            accentText = Lighten(accent, 0.45);
            accentSubtle = WithAlpha(accent, 0x33);
            success = Hex(0x6CCB5F);
            danger = Hex(0xFF6B6B);
            successBg = Hex(0x1F3A22);
            successStroke = Hex(0x3C6E3F);
            successText = Hex(0xA6E3A1);
            errorBg = Hex(0x442726);
            errorStroke = Hex(0x7A3533);
            errorText = Hex(0xFFB3B3);
            errorIcon = Hex(0xFF8A8A);
            warningBg = Hex(0x433519);
            warningStroke = Hex(0x6B5A2B);
            warningText = Hex(0xF5D28A);
            sliderTrack = Argb(0x4DFFFFFF);
            thumbOuter = Hex(0x3B3B3B);
            thumbStroke = Argb(0x33FFFFFF);
            titleHover = Argb(0x15FFFFFF);
            pillSuccessBg = Hex(0x1F3A22);
            pillSuccessText = Hex(0x6CCB5F);
            pillErrorBg = Hex(0x442726);
            pillErrorText = Hex(0xFF99A4);
        }

        void Put(string key, Color c) => res["Brush." + key] = Freeze(c);
        void PutAlpha(string key, Color c, byte a) => res["Brush." + key] = Freeze(Color.FromArgb(a, c.R, c.G, c.B));

        Put("Page", page);
        Put("WindowBackdrop", UseMica ? Colors.Transparent : page);
        Put("WindowStroke", windowStroke);
        Put("TextPrimary", textPrimary);
        Put("TextSecondary", textSecondary);
        Put("TextTertiary", textTertiary);
        Put("CardBackground", cardBg);
        Put("CardStroke", cardStroke);
        Put("Divider", divider);
        Put("ControlFill", controlFill);
        Put("ControlStroke", controlStroke);
        Put("ControlHover", controlHover);
        Put("ControlPressed", controlPressed);
        Put("Accent", accent);
        Put("AccentHover", accentHover);
        Put("AccentPressed", accentPressed);
        Put("AccentBorder", accentHover);
        Put("AccentText", accentText);
        Put("AccentSubtle", accentSubtle);
        Put("OnAccent", Colors.White);
        Put("Success", success);
        Put("Danger", danger);
        Put("SuccessBackground", successBg);
        Put("SuccessStroke", successStroke);
        Put("SuccessText", successText);
        Put("ErrorBackground", errorBg);
        Put("ErrorStroke", errorStroke);
        Put("ErrorText", errorText);
        Put("ErrorIcon", errorIcon);
        Put("WarningBackground", warningBg);
        Put("WarningStroke", warningStroke);
        Put("WarningText", warningText);
        Put("SliderTrack", sliderTrack);
        Put("ThumbOuter", thumbOuter);
        Put("ThumbStroke", thumbStroke);
        Put("TitleButtonHover", titleHover);
        Put("CloseHover", Hex(0xC42B1C));
        Put("ClosePressed", Hex(0xB3271E));
        Put("PillSuccessBackground", pillSuccessBg);
        Put("PillSuccessText", pillSuccessText);
        Put("PillErrorBackground", pillErrorBg);
        Put("PillErrorText", pillErrorText);
        PutAlpha("Transparent", Colors.Black, 0x00);
    }

    /// <summary>Applies rounded corners, immersive dark mode and the Mica backdrop (Windows 11 22H2+).</summary>
    public static void ApplyBackdrop(Window window, bool light)
    {
        IntPtr hwnd = new System.Windows.Interop.WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;

        int hrCorner = -1, hrDark = -1, hrBackdrop = -1;
        int corner = 2; // DWMWCP_ROUND
        try { hrCorner = DwmSetWindowAttribute(hwnd, DwmwaWindowCornerPreference, ref corner, sizeof(int)); } catch { /* ignore */ }
        int dark = light ? 0 : 1;
        try { hrDark = DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref dark, sizeof(int)); } catch { /* ignore */ }

        if (UseMica)
        {
            // Required for DWM materials on WPF: let the composition target have a transparent background and
            // extend the DWM frame over the whole client area, then request the Mica backdrop type.
            if (System.Windows.PresentationSource.FromVisual(window) is System.Windows.Interop.HwndSource source && source.CompositionTarget != null)
            {
                source.CompositionTarget.BackgroundColor = Colors.Transparent;
            }
            var margins = new Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 };
            try { DwmExtendFrameIntoClientArea(hwnd, ref margins); } catch { /* ignore */ }

            int backdrop = 2; // DWMSBT_MAINWINDOW (Mica)
            try { hrBackdrop = DwmSetWindowAttribute(hwnd, DwmwaSystemBackdropType, ref backdrop, sizeof(int)); } catch { /* ignore */ }
        }
        Logger.Info($"Backdrop: light={light} mica={UseMica} corner=0x{hrCorner:X8} dark=0x{hrDark:X8} backdrop=0x{hrBackdrop:X8}");
    }

    private static SolidColorBrush Freeze(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    private static Color Darken(Color c, double amount)
    {
        double f = 1.0 - amount;
        return Color.FromRgb((byte)Math.Round(c.R * f), (byte)Math.Round(c.G * f), (byte)Math.Round(c.B * f));
    }

    private static Color Lighten(Color c, double amount)
    {
        return Color.FromRgb(
            (byte)Math.Round(c.R + (255 - c.R) * amount),
            (byte)Math.Round(c.G + (255 - c.G) * amount),
            (byte)Math.Round(c.B + (255 - c.B) * amount));
    }

    private static Color WithAlpha(Color c, byte alpha) => Color.FromArgb(alpha, c.R, c.G, c.B);
}
