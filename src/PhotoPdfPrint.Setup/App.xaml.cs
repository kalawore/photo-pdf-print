using System.Diagnostics;
using System.Windows;

namespace PhotoPdfPrintSetup;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        bool uninstallRun = e.Args.Any(a => string.Equals(a, "--uninstall-run", StringComparison.OrdinalIgnoreCase));
        string exeName = Path.GetFileName(Environment.ProcessPath ?? "PhotoPdfPrintSetup.exe");
        bool uninstall = uninstallRun
                         || exeName.StartsWith("Uninstall", StringComparison.OrdinalIgnoreCase)
                         || e.Args.Any(a => string.Equals(a, "--uninstall", StringComparison.OrdinalIgnoreCase));

        if (uninstall && !uninstallRun)
        {
            // Run the uninstaller from a temp copy so the installation folder can be deleted completely.
            try
            {
                string self = Environment.ProcessPath ?? throw new InvalidOperationException("无法定位卸载程序路径。");
                string tempCopy = Path.Combine(Path.GetTempPath(), "PhotoPdfPrintUninstall-" + Guid.NewGuid().ToString("N")[..8] + ".exe");
                File.Copy(self, tempCopy, overwrite: true);
                Process.Start(new ProcessStartInfo(tempCopy, "--uninstall-run") { UseShellExecute = false });
            }
            catch (Exception ex)
            {
                MessageBox.Show("无法启动卸载程序：" + ex.Message, "Photo PDF Print", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            Shutdown(0);
            return;
        }

        InstallerTheme.Init(Resources);
        ShutdownMode = ShutdownMode.OnMainWindowClose;
        var window = new InstallerWindow(uninstallRun);
        MainWindow = window;
        window.Show();
    }
}
