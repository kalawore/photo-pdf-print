using System.Collections.Concurrent;

namespace PhotoPdfPrint;

/// <summary>Sequential worker that turns harvested job PDFs into image-only PDFs.</summary>
internal sealed class ConversionQueue : IDisposable
{
    private readonly BlockingCollection<string> _queue = new(new ConcurrentQueue<string>());
    private readonly Thread _worker;
    private readonly Func<AppConfig> _getConfig;
    private readonly Action<ConvertResult> _onSaved;
    private readonly Action<string, string> _onFailed;
    private volatile bool _disposed;

    public ConversionQueue(Func<AppConfig> getConfig, Action<ConvertResult> onSaved, Action<string, string> onFailed)
    {
        _getConfig = getConfig;
        _onSaved = onSaved;
        _onFailed = onFailed;
        _worker = new Thread(WorkerLoop) { IsBackground = true, Name = "ConversionWorker" };
        _worker.Start();
    }

    public void Enqueue(string pdfPath)
    {
        if (_disposed) return;
        try { _queue.Add(pdfPath); } catch (InvalidOperationException) { /* completing */ }
    }

    private void WorkerLoop()
    {
        Logger.Info("Conversion worker started.");
        foreach (string jobPath in _queue.GetConsumingEnumerable())
        {
            string fileName = Path.GetFileName(jobPath);
            try
            {
                if (!File.Exists(jobPath))
                {
                    Logger.Warn($"Job file vanished: {jobPath}");
                    continue;
                }
                // Snapshot the settings for this job so changes made in the settings window apply to the next job.
                AppConfig config = _getConfig();
                ConvertResult result = Task.Run(() => ImagePdfConverter.ConvertAsync(jobPath, config)).GetAwaiter().GetResult();
                Logger.Info($"Saved '{result.OutputPath}' ({result.Pages} pages, {result.SizeBytes} bytes, {result.Seconds:0.00}s, title='{result.Title}')");
                _onSaved(result);
            }
            catch (Exception ex)
            {
                Logger.Error($"Conversion failed for {fileName}", ex);
                _onFailed(fileName, Describe(ex));
            }
            finally
            {
                ImagePdfConverter.TryDelete(jobPath);
            }
        }
        Logger.Info("Conversion worker stopped.");
    }

    private static string Describe(Exception ex)
    {
        string msg = ex.Message;
        if (string.IsNullOrWhiteSpace(msg)) msg = ex.GetType().Name;
        // WinRT errors often carry only an HRESULT with English text; add a friendly hint for corrupt input
        if (ex is InvalidDataException || ex.HResult != 0)
            return "无法把该打印任务转换为图片 PDF（打印数据可能不完整，或页面过大）";
        return msg;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _queue.CompleteAdding();
    }
}
