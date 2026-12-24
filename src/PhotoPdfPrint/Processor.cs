using System.Diagnostics;

namespace PhotoPdfPrint;

internal sealed record JobOutcome(bool Ok, string OutputPath, int Pages, long SizeBytes, string Error);

/// <summary>
/// Headless, on-demand conversion: started by the scheduled task when a print job finishes
/// (PhotoPdfPrint.exe --process). It harvests the port file, converts it, records the result and exits.
/// </summary>
internal static class Processor
{
    private const string MutexName = @"Local\PhotoPdfPrint.Processor";

    public static List<JobOutcome> Run()
    {
        var outcomes = new List<JobOutcome>();
        try
        {
            AppPaths.EnsureDirs();
            Logger.Init();
            AppConfig config = AppConfig.Load();
            Logger.Info($"Processor started (dpi={config.Dpi}, quality={config.JpegQuality}, output='{(string.IsNullOrEmpty(config.OutputDir) ? "<follow-source>" : config.OutputDir)}').");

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
                while (sw.Elapsed < TimeSpan.FromMinutes(15))
                {
                    string? job = HarvestOne() ?? TakeLeftover();
                    if (job == null) break;
                    outcomes.Add(ProcessJob(job, config));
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

    private static JobOutcome ProcessJob(string jobPath, AppConfig config)
    {
        try
        {
            ConvertResult result = Task.Run(() => ImagePdfConverter.ConvertAsync(jobPath, config)).GetAwaiter().GetResult();
            Logger.Info($"Saved '{result.OutputPath}' ({result.Pages} pages, {result.SizeBytes} bytes, {result.Seconds:0.00}s, title='{result.Title}')");
            LastSavedStore.Save(new LastSavedInfo
            {
                SavedAt = DateTimeOffset.Now,
                Ok = true,
                FileName = Path.GetFileName(result.OutputPath),
                OutputPath = result.OutputPath,
                Pages = result.Pages,
                SizeBytes = result.SizeBytes,
                Message = "",
            });
            return new JobOutcome(true, result.OutputPath, result.Pages, result.SizeBytes, "");
        }
        catch (Exception ex)
        {
            Logger.Error($"Conversion failed for {Path.GetFileName(jobPath)}", ex);
            string message = Describe(ex);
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

    private static string Describe(Exception ex)
    {
        string msg = ex.Message;
        if (string.IsNullOrWhiteSpace(msg)) msg = ex.GetType().Name;
        // WinRT errors often carry only an HRESULT with English text; add a friendly hint for corrupt input
        if (ex is InvalidDataException || ex.HResult != 0)
            return "无法把该打印任务转换为图片 PDF（打印数据可能不完整，或页面过大）";
        return msg;
    }
}
