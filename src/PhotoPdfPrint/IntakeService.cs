using System.Diagnostics;

namespace PhotoPdfPrint;

/// <summary>
/// Watches the printer's local port file (incoming\job.pdf), takes ownership of each completed job
/// the moment the spooler releases it, and hands it over to the conversion queue.
/// </summary>
internal sealed class IntakeService : IDisposable
{
    private readonly ConversionQueue _queue;
    private readonly FileSystemWatcher _watcher;
    private readonly AutoResetEvent _signal = new(false);
    private readonly CancellationTokenSource _cts = new();
    private readonly Thread _thread;
    private volatile bool _disposed;

    public IntakeService(ConversionQueue queue)
    {
        _queue = queue;
        Directory.CreateDirectory(AppPaths.IncomingDir);
        Directory.CreateDirectory(AppPaths.WorkDir);

        _watcher = new FileSystemWatcher(AppPaths.IncomingDir, "job.pdf")
        {
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.CreationTime,
            IncludeSubdirectories = false,
            EnableRaisingEvents = true,
        };
        _watcher.Created += OnFsEvent;
        _watcher.Changed += OnFsEvent;
        _watcher.Deleted += OnFsEvent;
        _watcher.Renamed += OnFsEvent;
        _watcher.Error += (_, e) =>
        {
            Logger.Warn("FileSystemWatcher error: " + e.GetException()?.Message);
            _signal.Set();
        };

        _thread = new Thread(Run) { IsBackground = true, Name = "Intake" };
        _thread.Start();
    }

    private void OnFsEvent(object sender, FileSystemEventArgs e) => _signal.Set();

    private void Run()
    {
        Logger.Info($"Intake service started. Watching '{AppPaths.IncomingFile}'.");
        while (!_disposed && !_cts.IsCancellationRequested)
        {
            try
            {
                _signal.WaitOne(30);
                Harvest();
            }
            catch (Exception ex)
            {
                Logger.Error("Intake loop error", ex);
                Thread.Sleep(200);
            }
        }
        Logger.Info("Intake service stopped.");
    }

    /// <summary>
    /// Moves job.pdf out of the incoming folder. File.Move fails while the print spooler still holds
    /// the port file open; as soon as the job is finished and the handle is closed the rename succeeds
    /// atomically, which frees the port path for the next job.
    /// </summary>
    private void Harvest()
    {
        string incoming = AppPaths.IncomingFile;
        if (!File.Exists(incoming)) return;

        string dst = Path.Combine(AppPaths.WorkDir,
            $"job_{DateTime.Now:yyyyMMdd_HHmmss_fff}_{Guid.NewGuid().ToString("N")[..6]}.pdf");
        var sw = Stopwatch.StartNew();
        bool moved = false;
        long size = 0;

        while (!_disposed && !_cts.IsCancellationRequested)
        {
            try
            {
                File.Move(incoming, dst);
                moved = true;
                try { size = new FileInfo(dst).Length; } catch { }
                break;
            }
            catch (FileNotFoundException) { break; }
            catch (DirectoryNotFoundException) { break; }
            catch (IOException)
            {
                if (!File.Exists(incoming)) break; // consumed by someone else / deleted
                if (sw.Elapsed > TimeSpan.FromSeconds(180))
                {
                    Logger.Error("Timed out waiting for the spooler to release 'job.pdf'.");
                    return;
                }
                Thread.Sleep(1);
            }
            catch (UnauthorizedAccessException)
            {
                if (sw.Elapsed > TimeSpan.FromSeconds(180)) return;
                Thread.Sleep(5);
            }
        }

        if (moved)
        {
            Logger.Info($"Harvested print job: {Path.GetFileName(dst)} ({size} bytes, waited {sw.ElapsedMilliseconds} ms)");
            _queue.Enqueue(dst);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _watcher.EnableRaisingEvents = false; _watcher.Dispose(); } catch { }
        try { _cts.Cancel(); _signal.Set(); } catch { }
    }
}
