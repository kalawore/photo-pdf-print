using System.Drawing.Printing;

namespace PhotoPdfPrint;

internal static class PrinterHelper
{
    public static bool IsPrinterInstalled(string printerName)
    {
        try
        {
            foreach (string name in PrinterSettings.InstalledPrinters)
            {
                if (string.Equals(name, printerName, StringComparison.OrdinalIgnoreCase)) return true;
            }
        }
        catch
        {
            // ignore
        }
        return false;
    }
}
