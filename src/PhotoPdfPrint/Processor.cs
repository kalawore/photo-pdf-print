using System.Diagnostics;

namespace PhotoPdfPrint;

internal sealed record JobOutcome(bool Ok, string OutputPath, int Pages, long SizeBytes, string Error, bool Cancelled = false);

/// <summary>
/// On-demand conversion started by the scheduled task when a print job finishes (PhotoPdfPrint.exe --process).
/// For every harvested job it shows the save window, lets the user pick the destination and writes the
/// image-only PDF there; cancelling discards the job. It exits when no more jobs are waiting.
/// </summary>
internal sealed class Processor
{
    private const string MutexName = @"Local\PhotoPdfPrint.Processor";
    private static readonly TimeSpan MaxLifetime = TimeSpan.FromHours(2);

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
                acquired = mutex.WaitOne(TimeSpan.FromSeconds(180));
            }
            catch (AbandonedMutexException)
            {
                acquired = true;
            }
            if (!acquired)
            {
                Logger.Warn("Another processor instance is still busy; exiting.");
                return outcomes;
            }

            try
            {
                var sw = Stopwatch.StartNew();
                while (sw.Elapsed < MaxLifetime)
                {
                    string? job = HarvestOne() ?? TakeLeftover();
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

    private static string? HarvestOne()
    {
        string incoming = AppPaths.IncomingFile;
        if (!File.Exists(incoming)) return null;

        string dst = Path.Combine(AppPaths.WorkDir,
            $"job_{DateTime.Now:yyyyMMdd_HHmmss_fff}_{Guid.NewGuid().ToString("N")[..6]}.pdf");
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < TimeSpan.FromSeconds(30))
        {
            try
            {
                File.Move(incoming, dst);
                long size = 0;
                try { size = new FileInfo(dst).Length; } catch { }
                Logger.Info($"Harvested print job: {Path.GetFileName(dst)} ({size} bytes, waited {sw.ElapsedMilliseconds} ms)");
                return dst;
            }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
            catch (IOException)
            {
                if (!File.Exists(incoming)) return null;
                Thread.Sleep(2);
            }
            catch (UnauthorizedAccessException)
            {
                Thread.Sleep(5);
            }
        }
        Logger.Error("Timed out waiting for the spooler to release 'job.pdf'.");
        return null;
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

    private async Task<JobOutcome> ProcessJobAsync(string jobPath)
    {
        try
        {
            string title = PdfTitleReader.TryReadTitle(jobPath) ?? "";
            string suggested = TitleCleaner.BuildSuggestedFileName(title, DateTime.Now);
            string initialFolder = AppPaths.ResolveSaveFolder(_config);
            Logger.Info($"Job '{Path.GetFileName(jobPath)}' title='{title}' -> save window (suggested='{suggested}', folder='{initialFolder}')");

            var window = new SaveWindow(_light, _config, jobPath, suggested, initialFolder);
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
            Logger.Error($"Processing job {Path.GetFileName(jobPath)} failed", ex);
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
            ImagePdfConverter.TryDelete(jobPath);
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
