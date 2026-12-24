using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Security.Principal;
using System.Text;
using System.Xml;
using Microsoft.Win32;

namespace PhotoPdfPrintSetup;

internal sealed record StepProgress(int Index, string Status, string? Message = null);

internal sealed record SetupOutcome(bool Ok, string? Error, int FailedStep);

/// <summary>All install / uninstall work. Every step is idempotent so re-running the installer repairs an existing setup.</summary>
internal sealed class SetupEngine
{
    public const string ProductName = "Photo PDF Print";
    public const string Version = "2.0.0";
    public const string PrinterName = "Photo PDF Print";
    public const string DriverName = "Microsoft Print To PDF";
    public const string TaskName = "PhotoPdfPrint Process";
    public const string StartMenuShortcut = "Photo PDF Print.lnk";
    public const string UninstallShortcut = "卸载 Photo PDF Print.lnk";
    public const string LegacyShortcut = "Photo PDF Print Settings.lnk";
    private const string UninstallRegPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\PhotoPdfPrint";
    private const string RunRegPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string LegacyRunValue = "PhotoPdfPrint";
    private const string FastModeRunValue = "PhotoPdfPrintFastMode";

    public static readonly string[] InstallStepTitles =
    {
        "复制程序文件",
        "安装打印机与端口",
        "注册打印触发任务",
        "创建快捷方式与卸载入口",
        "清理旧版本组件",
    };

    public static readonly string[] UninstallStepTitles =
    {
        "停止相关进程",
        "移除打印触发任务",
        "移除打印机与端口",
        "移除快捷方式与注册信息",
        "移除程序文件",
    };

    public static string InstallDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), ProductName);
    public static string AppExe => Path.Combine(InstallDir, "PhotoPdfPrint.exe");
    public static string UninstallExe => Path.Combine(InstallDir, "Uninstall.exe");
    public static string DataDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PhotoPdfPrint");
    public static string IncomingDir => Path.Combine(DataDir, "incoming");
    public static string WorkDir => Path.Combine(DataDir, "work");
    public static string LogDir => Path.Combine(DataDir, "logs");
    public static string PortFile => Path.Combine(IncomingDir, "job.pdf");
    public static string StartMenuDir => Environment.GetFolderPath(Environment.SpecialFolder.Programs);
    private static string LegacyInstallDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "PhotoPdfPrint");

    private readonly Action<string> _log;

    public SetupEngine(Action<string> log) => _log = log;

    // =====================================================================================
    // Install
    // =====================================================================================

    public SetupOutcome Install(IProgress<StepProgress> progress)
    {
        Action[] steps =
        {
            StepCopyFiles,
            StepInstallPrinter,
            StepRegisterTrigger,
            StepCreateShortcutsAndRegistry,
            StepCleanupLegacy,
        };

        for (int i = 0; i < steps.Length; i++)
        {
            progress.Report(new StepProgress(i, "active"));
            try
            {
                steps[i]();
                progress.Report(new StepProgress(i, "done"));
            }
            catch (Exception ex)
            {
                _log($"STEP FAILED [{InstallStepTitles[i]}]: {ex}");
                progress.Report(new StepProgress(i, "error", ex.Message));
                return new SetupOutcome(false, ex.Message, i);
            }
        }
        return new SetupOutcome(true, null, -1);
    }

    private void StepCopyFiles()
    {
        KillPhotoProcesses();
        Directory.CreateDirectory(InstallDir);
        Directory.CreateDirectory(IncomingDir);
        Directory.CreateDirectory(WorkDir);
        Directory.CreateDirectory(LogDir);

        Assembly asm = Assembly.GetExecutingAssembly();
        using Stream? res = asm.GetManifestResourceStream("PhotoPdfPrint.exe.gz");
        if (res == null)
            throw new InvalidOperationException("安装包缺少程序负载（PhotoPdfPrint.exe.gz），请使用 build.ps1 重新生成安装包。");

        string tmp = AppExe + ".tmp";
        using (var gz = new GZipStream(res, CompressionMode.Decompress))
        using (var fs = File.Create(tmp))
        {
            gz.CopyTo(fs);
        }
        File.Move(tmp, AppExe, overwrite: true);

        string self = Environment.ProcessPath ?? throw new InvalidOperationException("无法定位安装程序自身路径。");
        if (!string.Equals(Path.GetFullPath(self), Path.GetFullPath(UninstallExe), StringComparison.OrdinalIgnoreCase))
            File.Copy(self, UninstallExe, overwrite: true);

        _log($"Copied files to '{InstallDir}' (app {new FileInfo(AppExe).Length} bytes).");
    }

    private void StepInstallPrinter()
    {
        string port = Q(PortFile);
        string script = $@"
$ProgressPreference = 'SilentlyContinue'
$ErrorActionPreference = 'Stop'
try {{
    $printer = {Q(PrinterName)}
    $driver = {Q(DriverName)}
    $port = {port}
    if (-not (Get-PrinterDriver -Name $driver -ErrorAction SilentlyContinue)) {{ Add-PrinterDriver -Name $driver }}
    if (-not (Get-PrinterPort -Name $port -ErrorAction SilentlyContinue)) {{ Add-PrinterPort -Name $port }}
    $p = Get-Printer -Name $printer -ErrorAction SilentlyContinue
    if (-not $p) {{
        Add-Printer -Name $printer -DriverName $driver -PortName $port
        Write-Output 'PRINTER_ADDED'
    }} elseif ($p.Name -cne $printer) {{
        Get-PrintJob -PrinterName $p.Name -ErrorAction SilentlyContinue | ForEach-Object {{ try {{ Remove-PrintJob -PrinterName $p.Name -ID $_.ID -ErrorAction Stop }} catch {{ }} }}
        Remove-Printer -Name $p.Name
        Start-Sleep -Milliseconds 1200
        Add-Printer -Name $printer -DriverName $driver -PortName $port
        Write-Output 'PRINTER_RECREATED'
    }} elseif ($p.PortName -ne $port) {{
        Set-Printer -Name $printer -PortName $port
        Write-Output 'PRINTER_PORT_UPDATED'
    }} else {{
        Write-Output 'PRINTER_OK'
    }}
    $final = Get-Printer -Name $printer -ErrorAction Stop
    Write-Output ('PRINTER=' + $final.Name + '|' + $final.PortName)
}} catch {{
    Write-Output ('ERROR: ' + $_.Exception.Message)
    exit 1
}}";
        var (code, output) = RunPowerShell(script, 90000);
        _log($"Printer setup exit={code}: {output}");
        if (code != 0 || !output.Contains("PRINTER=", StringComparison.Ordinal))
            throw new InvalidOperationException("安装打印机失败：" + FirstLine(output));
    }

    private void StepRegisterTrigger()
    {
        string user = WindowsIdentity.GetCurrent().Name;
        string exe = SecurityEscape(AppExe);
        string xml = $@"<?xml version=""1.0"" encoding=""UTF-16""?>
<Task version=""1.2"" xmlns=""http://schemas.microsoft.com/windows/2004/02/mit/task"">
  <RegistrationInfo>
    <Description>Photo PDF Print: pop up the save window on demand when a job is spooled or printed (no resident process)</Description>
  </RegistrationInfo>
  <Triggers>
    <EventTrigger>
      <Enabled>true</Enabled>
      <Subscription>&lt;QueryList&gt;&lt;Query Id=""0"" Path=""Microsoft-Windows-PrintService/Operational""&gt;&lt;Select Path=""Microsoft-Windows-PrintService/Operational""&gt;*[System[(EventID=800 or EventID=801 or EventID=307)]]&lt;/Select&gt;&lt;/Query&gt;&lt;/QueryList&gt;</Subscription>
    </EventTrigger>
  </Triggers>
  <Principals>
    <Principal id=""Author"">
      <UserId>{SecurityEscape(user)}</UserId>
      <LogonType>InteractiveToken</LogonType>
      <RunLevel>LeastPrivilege</RunLevel>
    </Principal>
  </Principals>
  <Settings>
    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
    <AllowHardTerminate>true</AllowHardTerminate>
    <StartWhenAvailable>false</StartWhenAvailable>
    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
    <IdleSettings><StopOnIdleEnd>false</StopOnIdleEnd><RestartOnIdle>false</RestartOnIdle></IdleSettings>
    <AllowStartOnDemand>true</AllowStartOnDemand>
    <Enabled>true</Enabled>
    <Hidden>false</Hidden>
    <RunOnlyIfIdle>false</RunOnlyIfIdle>
    <WakeToRun>false</WakeToRun>
    <ExecutionTimeLimit>PT2H</ExecutionTimeLimit>
    <Priority>7</Priority>
  </Settings>
  <Actions Context=""Author"">
    <Exec>
      <Command>{exe}</Command>
      <Arguments>--process</Arguments>
    </Exec>
  </Actions>
</Task>";
        string xmlPath = Path.Combine(Path.GetTempPath(), "PhotoPdfPrint-task.xml");
        File.WriteAllText(xmlPath, xml, new UnicodeEncoding(false, true));

        var (c1, o1) = RunTool("schtasks.exe", $"/Create /TN \"{TaskName}\" /XML \"{xmlPath}\" /F", 60000);
        TryDeleteFile(xmlPath);
        _log($"schtasks /Create exit={c1}: {o1.Trim()}");
        if (c1 != 0) throw new InvalidOperationException("注册打印触发任务失败：" + FirstLine(o1));

        // The event trigger needs the PrintService operational log, which is disabled by default.
        var (c2, o2) = RunTool("wevtutil.exe", "sl Microsoft-Windows-PrintService/Operational /e:true", 30000);
        _log($"wevtutil enable exit={c2}: {o2.Trim()}");
        if (c2 != 0) throw new InvalidOperationException("启用打印事件日志失败：" + FirstLine(o2));
    }

    private void StepCreateShortcutsAndRegistry()
    {
        string programs = Q(StartMenuDir);
        string appExe = Q(AppExe);
        string uninstallExe = Q(UninstallExe);
        string installDir = Q(InstallDir);
        string script = $@"
$ProgressPreference = 'SilentlyContinue'
$ErrorActionPreference = 'Stop'
try {{
    $ws = New-Object -ComObject WScript.Shell
    $programs = {programs}
    $app = {appExe}
    $uninst = {uninstallExe}
    New-Item -ItemType Directory -Force -Path $programs | Out-Null
    $s = $ws.CreateShortcut((Join-Path $programs {Q(StartMenuShortcut)}))
    $s.TargetPath = $app
    $s.WorkingDirectory = {installDir}
    $s.Description = 'Photo PDF Print'
    $s.IconLocation = ($app + ',0')
    $s.Save()
    $u = $ws.CreateShortcut((Join-Path $programs {Q(UninstallShortcut)}))
    $u.TargetPath = $uninst
    $u.WorkingDirectory = $app.Substring(0, $app.LastIndexOf('\'))
    $u.Description = 'Uninstall Photo PDF Print'
    $u.IconLocation = ($uninst + ',0')
    $u.Save()
    Write-Output 'SHORTCUTS_OK'
}} catch {{
    Write-Output ('ERROR: ' + $_.Exception.Message)
    exit 1
}}";
        var (code, output) = RunPowerShell(script, 60000);
        _log($"Shortcuts exit={code}: {output}");
        if (code != 0 || !output.Contains("SHORTCUTS_OK", StringComparison.Ordinal))
            throw new InvalidOperationException("创建开始菜单快捷方式失败：" + FirstLine(output));

        // "应用和功能" entry
        using RegistryKey key = Registry.LocalMachine.CreateSubKey(UninstallRegPath) ?? throw new InvalidOperationException("无法写入卸载注册表项。");
        key.SetValue("DisplayName", ProductName, RegistryValueKind.String);
        key.SetValue("DisplayVersion", Version, RegistryValueKind.String);
        key.SetValue("Publisher", ProductName, RegistryValueKind.String);
        key.SetValue("InstallLocation", InstallDir, RegistryValueKind.String);
        key.SetValue("DisplayIcon", AppExe, RegistryValueKind.String);
        key.SetValue("UninstallString", "\"" + UninstallExe + "\"", RegistryValueKind.String);
        key.SetValue("NoModify", 1, RegistryValueKind.DWord);
        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        long sizeKb = 0;
        try
        {
            foreach (string f in Directory.GetFiles(InstallDir)) sizeKb += new FileInfo(f).Length;
            sizeKb = (sizeKb + 1023) / 1024;
        }
        catch { /* ignore */ }
        key.SetValue("EstimatedSize", (int)Math.Min(sizeKb, int.MaxValue), RegistryValueKind.DWord);
        _log("Uninstall registry entry written.");
    }

    private void StepCleanupLegacy()
    {
        // v1.x leftovers: tray autostart, per-user program folder and old settings shortcut.
        try
        {
            using RegistryKey? run = Registry.CurrentUser.OpenSubKey(RunRegPath, writable: true);
            if (run?.GetValue(LegacyRunValue) != null)
            {
                run.DeleteValue(LegacyRunValue, throwOnMissingValue: false);
                _log("Removed legacy autostart entry.");
            }
        }
        catch (Exception ex) { _log("Legacy Run cleanup: " + ex.Message); }

        TryDeleteDirectory(LegacyInstallDir);
        TryDeleteFile(Path.Combine(StartMenuDir, LegacyShortcut));
        // Older builds used a lower-case printer name; StepInstallPrinter already re-created it if needed.
        _log("Legacy cleanup done.");
    }

    // =====================================================================================
    // Uninstall
    // =====================================================================================

    public SetupOutcome Uninstall(IProgress<StepProgress> progress)
    {
        Action[] steps =
        {
            StepStopProcesses,
            StepRemoveTrigger,
            StepRemovePrinter,
            StepRemoveShortcutsAndRegistry,
            StepRemoveProgramFiles,
        };

        for (int i = 0; i < steps.Length; i++)
        {
            progress.Report(new StepProgress(i, "active"));
            try
            {
                steps[i]();
                progress.Report(new StepProgress(i, "done"));
            }
            catch (Exception ex)
            {
                _log($"STEP FAILED [{UninstallStepTitles[i]}]: {ex}");
                progress.Report(new StepProgress(i, "error", ex.Message));
                return new SetupOutcome(false, ex.Message, i);
            }
        }
        return new SetupOutcome(true, null, -1);
    }

    private void StepStopProcesses()
    {
        KillPhotoProcesses();
        Thread.Sleep(300);
        _log("Stopped PhotoPdfPrint processes.");
    }

    private void StepRemoveTrigger()
    {
        var (c1, o1) = RunTool("schtasks.exe", $"/Delete /TN \"{TaskName}\" /F", 30000);
        _log($"schtasks /Delete exit={c1}: {o1.Trim()}");
        var (c2, o2) = RunTool("wevtutil.exe", "sl Microsoft-Windows-PrintService/Operational /e:false", 30000);
        _log($"wevtutil disable exit={c2}: {o2.Trim()}");
        // Missing task / log is not an error during uninstall.
    }

    private void StepRemovePrinter()
    {
        string script = $@"
$ProgressPreference = 'SilentlyContinue'
$ErrorActionPreference = 'Continue'
$printer = {Q(PrinterName)}
$port = {Q(PortFile)}
$p = Get-Printer -Name $printer -ErrorAction SilentlyContinue
if ($p) {{
    Get-PrintJob -PrinterName $p.Name -ErrorAction SilentlyContinue | ForEach-Object {{ try {{ Remove-PrintJob -PrinterName $p.Name -ID $_.ID -ErrorAction Stop }} catch {{ }} }}
    Remove-Printer -Name $p.Name -ErrorAction SilentlyContinue
    Start-Sleep -Milliseconds 800
    Write-Output 'PRINTER_REMOVED'
}} else {{
    Write-Output 'PRINTER_NOT_FOUND'
}}
if (Get-PrinterPort -Name $port -ErrorAction SilentlyContinue) {{
    Remove-PrinterPort -Name $port -ErrorAction SilentlyContinue
    Write-Output 'PORT_REMOVED'
}} else {{
    Write-Output 'PORT_NOT_FOUND'
}}
Write-Output 'PRINTER_STEP_DONE'";
        var (code, output) = RunPowerShell(script, 90000);
        _log($"Remove printer exit={code}: {output}");
        if (!output.Contains("PRINTER_STEP_DONE", StringComparison.Ordinal))
            throw new InvalidOperationException("移除打印机失败：" + FirstLine(output));
    }

    private void StepRemoveShortcutsAndRegistry()
    {
        TryDeleteFile(Path.Combine(StartMenuDir, StartMenuShortcut));
        TryDeleteFile(Path.Combine(StartMenuDir, UninstallShortcut));
        TryDeleteFile(Path.Combine(StartMenuDir, LegacyShortcut));

        try { Registry.LocalMachine.DeleteSubKeyTree(UninstallRegPath, throwOnMissingSubKey: false); } catch (Exception ex) { _log("Uninstall key: " + ex.Message); }
        try
        {
            using RegistryKey? run = Registry.CurrentUser.OpenSubKey(RunRegPath, writable: true);
            run?.DeleteValue(LegacyRunValue, throwOnMissingValue: false);
            run?.DeleteValue(FastModeRunValue, throwOnMissingValue: false);
        }
        catch (Exception ex) { _log("Run key: " + ex.Message); }
        _log("Shortcuts and registry entries removed.");
    }

    private void StepRemoveProgramFiles()
    {
        TryDeleteDirectory(InstallDir);
        TryDeleteDirectory(DataDir);
        TryDeleteDirectory(LegacyInstallDir);
        _log("Program and data folders removed (output PDFs in Documents are untouched).");
    }

    // =====================================================================================
    // Helpers
    // =====================================================================================

    public static void KillPhotoProcesses()
    {
        foreach (Process p in Process.GetProcessesByName("PhotoPdfPrint"))
        {
            try
            {
                p.Kill(entireProcessTree: true);
                p.WaitForExit(3000);
            }
            catch
            {
                // already gone
            }
        }
    }

    private static string Q(string value) => "'" + value.Replace("'", "''") + "'";

    private static string SecurityEscape(string value) =>
        value.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;").Replace("'", "&apos;");

    private static string FirstLine(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "(无输出)";
        string[] lines = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        foreach (string line in lines)
        {
            string t = line.Trim();
            if (t.Length > 0) return t.Length > 300 ? t[..300] : t;
        }
        return "(无输出)";
    }

    public static bool TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
                return true;
            }
        }
        catch
        {
            // ignore
        }
        return false;
    }

    public static void TryDeleteDirectory(string dir)
    {
        if (!Directory.Exists(dir)) return;
        for (int attempt = 0; attempt < 8; attempt++)
        {
            try
            {
                Directory.Delete(dir, recursive: true);
                return;
            }
            catch
            {
                Thread.Sleep(250);
            }
        }
    }

    private (int Code, string Output) RunPowerShell(string script, int timeoutMs)
    {
        string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
        return RunProcess("powershell.exe", $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand {encoded}", timeoutMs);
    }

    private (int Code, string Output) RunTool(string exe, string arguments, int timeoutMs) => RunProcess(exe, arguments, timeoutMs);

    private (int Code, string Output) RunProcess(string fileName, string arguments, int timeoutMs)
    {
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        using Process p = Process.Start(psi) ?? throw new InvalidOperationException("无法启动 " + fileName);
        Task<string> so = p.StandardOutput.ReadToEndAsync();
        Task<string> se = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(timeoutMs))
        {
            try { p.Kill(entireProcessTree: true); } catch { /* ignore */ }
            return (-1, "timeout: " + fileName);
        }
        string output = (so.GetAwaiter().GetResult() + " " + se.GetAwaiter().GetResult()).Trim();
        return (p.ExitCode, output);
    }
}
