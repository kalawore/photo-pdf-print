param(
    [string]$UserLocalAppData = $env:LOCALAPPDATA,
    [string]$UserProfile = $env:USERPROFILE,
    [switch]$KeepData
)

# Removes the "Photo PDF Print" printer, its port, shortcuts, autostart entry and the tray helper.
# Finished PDFs in Documents\Photo PDF Print are never touched.

$ErrorActionPreference = 'Continue'
$printer = 'Photo PDF Print'
$base = Join-Path $UserLocalAppData 'PhotoPdfPrint'
$port = Join-Path $base 'incoming\job.pdf'
$installDir = Join-Path $UserLocalAppData 'Programs\PhotoPdfPrint'
$log = Join-Path $env:TEMP 'photopdf_uninstall.log'

function Log([string]$m) {
    $line = "[{0}] {1}" -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), $m
    Add-Content -Path $log -Value $line -Encoding UTF8
}

Set-Content -Path $log -Value '=== Photo PDF Print uninstall ===' -Encoding UTF8
$rc = 0

try {
    $principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
    if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        Log 'ERROR: administrator rights are required.'
        exit 5
    }

    Get-Process -Name 'PhotoPdfPrint' -ErrorAction SilentlyContinue | Stop-Process -Force
    Start-Sleep -Milliseconds 600
    Log 'Stopped tray helper.'

    $p = Get-Printer -Name $printer -ErrorAction SilentlyContinue
    if ($p) {
        Get-PrintJob -PrinterName $p.Name -ErrorAction SilentlyContinue | ForEach-Object {
            try { Remove-PrintJob -PrinterName $p.Name -ID $_.ID -ErrorAction Stop } catch { }
        }
        Remove-Printer -Name $p.Name -ErrorAction Stop
        Log "Printer removed: $($p.Name)"
        Start-Sleep -Milliseconds 800
    } else {
        Log 'Printer not present.'
    }

    $pt = Get-PrinterPort -Name $port -ErrorAction SilentlyContinue
    if ($pt) {
        try {
            Remove-PrinterPort -Name $port -ErrorAction Stop
            Log "Port removed: $port"
        } catch {
            Log ('Remove-PrinterPort failed: ' + $_.Exception.Message)
        }
    } else {
        Log 'Port not present.'
    }

    $runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
    if (Get-ItemProperty -Path $runKey -Name 'PhotoPdfPrint' -ErrorAction SilentlyContinue) {
        Remove-ItemProperty -Path $runKey -Name 'PhotoPdfPrint' -ErrorAction SilentlyContinue
        Log 'Autostart entry removed.'
    }

    $lnkPath = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\Photo PDF Print Settings.lnk'
    if (Test-Path -LiteralPath $lnkPath) {
        Remove-Item -LiteralPath $lnkPath -Force -ErrorAction SilentlyContinue
        Log 'Start menu shortcut removed.'
    }

    if (Test-Path -LiteralPath $installDir) {
        Remove-Item -LiteralPath $installDir -Recurse -Force -ErrorAction SilentlyContinue
        Log "Program folder removed: $installDir"
    }

    if (-not $KeepData -and (Test-Path -LiteralPath $base)) {
        Remove-Item -LiteralPath $base -Recurse -Force -ErrorAction SilentlyContinue
        Log "Data folder removed: $base"
    } elseif ($KeepData) {
        Log 'Data folder kept (-KeepData).'
    }

    Log '=== uninstall finished ==='
} catch {
    Log ('ERROR: ' + $_.Exception.Message)
    $rc = 1
}

exit $rc
