param(
    [string]$UserLocalAppData = $env:LOCALAPPDATA,
    [string]$UserProfile = $env:USERPROFILE,
    [switch]$NoLaunch
)

# Installs the "Photo PDF Print" virtual printer and its tray helper for the current user.
# Must run elevated - the bundled PhotoPdfPrintSetup.exe handles the UAC prompt.

$ErrorActionPreference = 'Continue'
$here = $PSScriptRoot
$printer = 'Photo PDF Print'
$driver = 'Microsoft Print To PDF'
$base = Join-Path $UserLocalAppData 'PhotoPdfPrint'
$incoming = Join-Path $base 'incoming'
$port = Join-Path $incoming 'job.pdf'
$installDir = Join-Path $UserLocalAppData 'Programs\PhotoPdfPrint'
$exePath = Join-Path $installDir 'PhotoPdfPrint.exe'
$logDir = Join-Path $base 'logs'

New-Item -ItemType Directory -Force -Path $logDir | Out-Null
New-Item -ItemType Directory -Force -Path $incoming | Out-Null
New-Item -ItemType Directory -Force -Path (Join-Path $base 'work') | Out-Null
$log = Join-Path $logDir 'install.log'

function Log([string]$m) {
    $line = "[{0}] {1}" -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), $m
    Add-Content -Path $log -Value $line -Encoding UTF8
}

Set-Content -Path $log -Value '=== Photo PDF Print install ===' -Encoding UTF8
$rc = 0

try {
    $principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
    if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        Log 'ERROR: administrator rights are required.'
        exit 5
    }

    # 1. Copy the tray application
    $srcExe = Join-Path $here 'app\PhotoPdfPrint.exe'
    New-Item -ItemType Directory -Force -Path $installDir | Out-Null
    if (Test-Path -LiteralPath $srcExe) {
        Get-Process -Name 'PhotoPdfPrint' -ErrorAction SilentlyContinue | Stop-Process -Force
        Start-Sleep -Milliseconds 600
        Copy-Item -LiteralPath $srcExe -Destination $exePath -Force
        Log "Copied application to $installDir"
    } else {
        Log "WARN: app\PhotoPdfPrint.exe not found next to the installer ($srcExe)"
    }

    # 2. Make sure the Microsoft Print To PDF driver is available
    $drv = Get-PrinterDriver -Name $driver -ErrorAction SilentlyContinue
    if (-not $drv) {
        try {
            Add-PrinterDriver -Name $driver -ErrorAction Stop
            Log "Driver registered: $driver"
        } catch {
            Log ('Add-PrinterDriver failed: ' + $_.Exception.Message)
        }
    } else {
        Log "Driver already available: $driver"
    }

    # 3. Local port pointing at the fixed spool file (same path the app watches)
    $existingPort = Get-PrinterPort -Name $port -ErrorAction SilentlyContinue
    if (-not $existingPort) {
        Add-PrinterPort -Name $port -ErrorAction Stop
        Log "Port added: $port"
    } else {
        Log "Port already exists: $port"
    }

    # 4. The printer itself. Windows printer names are case-insensitive, so a legacy lower-case
    #    name has to be re-created (not renamed) to get the canonical display name.
    $p = Get-Printer -Name $printer -ErrorAction SilentlyContinue
    if (-not $p) {
        Add-Printer -Name $printer -DriverName $driver -PortName $port -ErrorAction Stop
        Log "Printer added: $printer"
    } elseif ($p.Name -cne $printer) {
        $oldName = $p.Name
        Get-PrintJob -PrinterName $oldName -ErrorAction SilentlyContinue | ForEach-Object {
            try { Remove-PrintJob -PrinterName $oldName -ID $_.ID -ErrorAction Stop } catch { }
        }
        Remove-Printer -Name $oldName -ErrorAction Stop
        Start-Sleep -Milliseconds 1200
        Add-Printer -Name $printer -DriverName $driver -PortName $port -ErrorAction Stop
        Log "Printer re-created: '$oldName' -> '$printer'"
    } elseif ($p.PortName -ne $port) {
        Set-Printer -Name $printer -PortName $port -ErrorAction Stop
        Log "Printer port updated to: $port"
    } else {
        Log 'Printer already configured.'
    }

    # 5. Start menu shortcut that opens the settings window
    $startMenu = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs'
    $lnkPath = Join-Path $startMenu 'Photo PDF Print Settings.lnk'
    if (Test-Path -LiteralPath $exePath) {
        try {
            $ws = New-Object -ComObject WScript.Shell
            $sc = $ws.CreateShortcut($lnkPath)
            $sc.TargetPath = $exePath
            $sc.Arguments = '--settings'
            $sc.WorkingDirectory = $installDir
            $sc.Description = 'Photo PDF Print settings'
            $sc.IconLocation = ($exePath + ',0')
            $sc.Save()
            Log "Start menu shortcut written: $lnkPath"
        } catch {
            Log ('Shortcut creation failed: ' + $_.Exception.Message)
        }
    }

    # 6. Autostart at logon (per-user Run key)
    $runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
    $quotedExe = '"' + $exePath + '"'
    New-ItemProperty -Path $runKey -Name 'PhotoPdfPrint' -Value $quotedExe -PropertyType String -Force | Out-Null
    Log "Autostart entry written (HKCU Run): $quotedExe"

    # 7. Start the tray helper now (de-elevated through explorer.exe) unless the caller launches it
    if ($NoLaunch) {
        Log 'Launch skipped (-NoLaunch).'
    } elseif (-not (Get-Process -Name 'PhotoPdfPrint' -ErrorAction SilentlyContinue)) {
        if (Test-Path -LiteralPath $exePath) {
            Start-Process -FilePath 'explorer.exe' -ArgumentList $quotedExe
            Log 'Tray helper launched.'
        }
    } else {
        Log 'Tray helper already running.'
    }

    $final = Get-Printer -Name $printer -ErrorAction SilentlyContinue
    if ($final) {
        Log ("OK: printer='{0}' driver='{1}' port='{2}'" -f $final.Name, $final.DriverName, $final.PortName)
    } else {
        Log 'ERROR: printer not found after installation.'
        $rc = 1
    }
} catch {
    Log ('ERROR: ' + $_.Exception.Message)
    $rc = 1
}

Log ("=== install finished, exit code $rc ===")
exit $rc
