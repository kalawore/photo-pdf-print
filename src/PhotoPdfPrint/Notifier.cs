using System.Drawing;
using System.Windows.Forms;

namespace PhotoPdfPrint;

/// <summary>Shows a transient tray balloon from the short-lived headless conversion process (no resident tray icon).</summary>
internal static class Notifier
{
    private static NotifyIcon? _icon;
    private static Icon? _appIcon;

    public static void Show(string title, string text, ToolTipIcon tipIcon)
    {
        try
        {
            if (_icon == null)
            {
                _appIcon = AppIcon.Create();
                _icon = new NotifyIcon
                {
                    Icon = _appIcon,
                    Text = AppPaths.AppDisplayName,
                    Visible = true,
                };
            }
            if (text.Length > 250) text = text[..247] + "...";
            _icon.ShowBalloonTip(5000, title, text, tipIcon);
        }
        catch (Exception ex)
        {
            Logger.Warn("Notification failed: " + ex.Message);
        }
    }

    public static void Dispose()
    {
        try
        {
            if (_icon != null)
            {
                _icon.Visible = false;
                _icon.Dispose();
                _icon = null;
            }
        }
        catch
        {
            // ignore
        }
        try
        {
            _appIcon?.Dispose();
            _appIcon = null;
        }
        catch
        {
            // ignore
        }
    }
}
