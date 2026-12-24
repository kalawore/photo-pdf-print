using System.Diagnostics;

namespace PhotoPdfPrint;

internal sealed record JobOutcome(bool Ok, string OutputPath, int Pages, long SizeBytes, string Error, bool Cancelled = false);

/// <summary>
/// A print job handed to the save window: either already in the work folder (leftover from a previous run)
/// or still being written into the port file by the spooler (early trigger: the window opens before the PDF
/// is complete and fills in the details once it is).
/// </summary>
internal sealed class PendingJob
{
    public string? ReadyPath { get; init; }
    public string? IncomingPath { get; init; }

    /// <summary>Set on the worker thread as soon as the port file has been moved into the work folder.</summary>
    public volatile string? HarvestedPath;
}

/// <summary>
/// On-demand conversion started by the scheduled task when a print job is spooled / printed
/// (PhotoPdfPrint.exe --process). For every job it shows the save window, lets the user pick the
/// destination and writes the image-only PDF there; cancelling discards the job.
/// </summary>
internal sealed class Processor
{
    private const string MutexName = @"Local\PhotoPdfPrint.Processor";
    private static readonly TimeSpan MaxLifetime = TimeSpan.FromHours(2);

    /// <summary>
    /// The task fires on the early spooler events (800 "Spooling job" / 801 "Printing job") as well as on
    /// 307 ("document printed"). Early events arrive before job.pdf exists, so the first job lookup waits
    /// briefly for the port file to appear; events raised for other printers never produce the file and
    /// simply time out.
    /// </summary>
    private const int WaitForJobMs = 3500;

    private readonly AppConfig _config;
    private readonly bool _light;

    public Processor(AppConfig config, bool light)
    {
        _config = config;
        _light = light;
    }

    public async Task<List<JobOutcome>> RunAsync()
    {
        var outcomes = new List<JobOutcome>();
        try
        {
            AppPaths.EnsureDirs();
            Logger.Info($"Processor started (dpi={_config.Dpi}, quality={_config.JpegQuality}, saveDir='{_config.SaveDialogDir}', lastSaveDir='{_config.LastSaveDir}').");

            using var mutex = new Mutex(false, MutexName);
            bool acquired;
            try
            {
                acquired = mutex.WaitOne(0);
            }
            catch (AbandonedMutexException)
            {
                acquired = true;
            }
            if (!acquired)
            {
                // A running instance keeps harvesting until the queue is empty, so it will cover this job too.
                Logger.Info("Another processor instance is already handling the print queue; exiting.");
                return outcomes;
            }

            try
            {
                var sw = Stopwatch.StartNew();
                PendingJob? job = NextJob(waitForPortFile: true);
                if (job == null)
                {
                    Logger.Info($"No print job file arrived within {WaitForJobMs} ms (event came from another printer); exiting.");
                    return outcomes;
                }
                outcomes.Add(await ProcessJobAsync(job));

                while (sw.Elapsed < MaxLifetime)
                {
                    job = NextJob(waitForPortFile: false);
                    if (job == null) break;
                    outcomes.Add(await ProcessJobAsync(job));
                }
                Logger.Info($"Processor finished, {outcomes.Count} job(s) handled in {sw.ElapsedMilliseconds} ms.");
            }
            finally
            {
                try { mutex.ReleaseMutex(); } catch { /* ignore */ }
            }
        }
        catch (Exception ex)
        {
            Logger.Error("Processor crashed", ex);
        }
        return outcomes;
    }

    /// <summary>
    /// Picks the next job: a leftover in the work folder (already harvested), or the port file once the
    /// spooler has created it. With <paramref name="waitForPortFile"/> the lookup waits up to
    /// <see cref="WaitForJobMs"/> for job.pdf to appear, because early trigger events precede the file.
    /// </summary>
    private static PendingJob? NextJob(bool waitForPortFile)
    {
        string? leftover = TakeLeftover();
        if (leftover != null) return new PendingJob { ReadyPath = leftover };

        string incoming = AppPaths.IncomingFile;
        var wait = Stopwatch.StartNew();
        while (true)
        {
            if (File.Exists(incoming)) return new PendingJob { IncomingPath = incoming };
            if (!waitForPortFile || wait.ElapsedMilliseconds >= WaitForJobMs) return null;
            Thread.Sleep(8);
        }
    }

    private static string? TakeLeftover()
    {
        try
        {
            return Directory.GetFiles(AppPaths.WorkDir, "job_*.pdf")
                .OrderBy(File.GetLastWriteTimeUtc)
                .FirstOrDefault();
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Moves job.pdf into the work folder once the PDF is completely written. The spooler keeps the port file
    /// locked while it writes, so File.Move throws a sharing violation until the job is finished; retry until
    /// it is released. <paramref name="onHarvested"/> is invoked on the worker thread right after the move.
    /// </summary>
    internal static string? TakeIncomingFile(string incoming, CancellationToken ct, Action<string>? onHarvested = null)
    {
        string dst = Path.Combine(AppPaths.WorkDir,
            $"job_{DateTime.Now:yyyyMMdd_HHmmss_fff}_{Guid.NewGuid().ToString("N")[..6]}.pdf");
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < TimeSpan.FromSeconds(30))
        {
            if (ct.IsCancellationRequested) return null;
            try
            {
                if (!File.Exists(incoming))
                {
                    Thread.Sleep(8);
                    continue;
                }
                File.Move(incoming, dst);
                onHarvested?.Invoke(dst);
                long size = 0;
                try { size = new FileInfo(dst).Length; } catch { }
                Logger.Info($"Harvested print job: {Path.GetFileName(dst)} ({size} bytes, waited {sw.ElapsedMilliseconds} ms)");
                return dst;
            }
            catch (FileNotFoundException) { Thread.Sleep(6); }
            catch (DirectoryNotFoundException) { return null; }
            catch (IOException) { Thread.Sleep(4); }
            catch (UnauthorizedAccessException) { Thread.Sleep(8); }
        }
        Logger.Error("Timed out waiting for the spooler to release 'job.pdf'.");
        return null;
    }

    private async Task<JobOutcome> ProcessJobAsync(PendingJob job)
    {
        try
        {
            string initialFolder = AppPaths.ResolveSaveFolder(_config);
            Logger.Info(job.ReadyPath != null
                ? $"Leftover job '{Path.GetFileName(job.ReadyPath)}' -> save window (folder='{initialFolder}')"
                : $"Port file detected -> opening save window while the spooler finishes (folder='{initialFolder}')");

            var window = new SaveWindow(_light, _config, job, initialFolder);
            bool? result = window.ShowDialog();

            if (result == true && window.ResultDocument is { } doc && !string.IsNullOrEmpty(window.ResultPath))
            {
                string path = window.ResultPath;
                long size = 0;
                try { size = new FileInfo(path).Length; } catch { /* ignore */ }
                Logger.Info($"Saved '{path}' ({doc.Pages.Count} pages, {size} bytes, title='{doc.Title}')");

                LastSavedStore.Save(new LastSavedInfo
                {
                    SavedAt = DateTimeOffset.Now,
                    Ok = true,
                    FileName = Path.GetFileName(path),
                    OutputPath = path,
                    Pages = doc.Pages.Count,
                    SizeBytes = size,
                    Message = "",
                });
                RememberFolder(Path.GetDirectoryName(path));
                return new JobOutcome(true, path, doc.Pages.Count, size, "");
            }

            Logger.Info("Save window closed without saving; print job discarded.");
            return new JobOutcome(false, "", 0, 0, "", Cancelled: true);
        }
        catch (Exception ex)
        {
            Logger.Error("Processing print job failed", ex);
            string message = ErrorText.Describe(ex);
            LastSavedStore.Save(new LastSavedInfo
            {
                SavedAt = DateTimeOffset.Now,
                Ok = false,
                Message = message,
            });
            return new JobOutcome(false, "", 0, 0, message);
        }
        finally
        {
            string? harvested = job.HarvestedPath;
            if (harvested == null && job.ReadyPath == null)
            {
                // a harvest cancelled at the same instant may still be completing on the worker thread
                Thread.Sleep(40);
                harvested = job.HarvestedPath;
            }
            if (harvested != null)
            {
                ImagePdfConverter.TryDelete(harvested);
            }
            else if (job.ReadyPath == null)
            {
                DiscardIncomingBestEffort();
            }
        }
    }

    /// <summary>Removes job.pdf left behind when the window was closed before the job could be taken.</summary>
    private static void DiscardIncomingBestEffort()
    {
        string incoming = AppPaths.IncomingFile;
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < 2500)
        {
            try
            {
                if (!File.Exists(incoming)) return;
                File.Delete(incoming);
                Logger.Info("Removed pending print job file after the save window was closed early.");
                return;
            }
            catch (IOException) { Thread.Sleep(25); }
            catch (UnauthorizedAccessException) { Thread.Sleep(25); }
        }
    }

    /// <summary>Remembers the folder the user just saved to, so the next save window opens there by default.</summary>
    private void RememberFolder(string? folder)
    {
        string? normalized = AppPaths.NormalizeFolder(folder);
        if (normalized == null) return;
        _config.LastSaveDir = normalized;
        try
        {
            AppConfig latest = AppConfig.Load();
            if (!string.Equals(latest.LastSaveDir, normalized, StringComparison.OrdinalIgnoreCase))
            {
                latest.LastSaveDir = normalized;
                AppConfig.Save(latest);
            }
        }
        catch (Exception ex)
        {
            Logger.Warn("Remembering save folder failed: " + ex.Message);
        }
    }
}
