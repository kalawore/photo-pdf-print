param(
    [string]$Configuration = 'Release',
    [string]$Version = '2.2.0',
    [string]$OutputDir = ''
)

# Builds the single-file installer:
#   1. publishes the PhotoPdfPrint app (single-file exe)
#   2. compresses it and embeds it into PhotoPdfPrintSetup (installer / uninstaller, single exe)
#   3. writes dist\PhotoPdfPrintSetup.exe and dist\PhotoPdfPrint-Setup-<Version>.exe

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
if (-not $OutputDir) { $OutputDir = Join-Path $repoRoot 'dist' }
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "Version must look like 1.2.3 (got '$Version')" }
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw 'dotnet SDK 8.0 or newer is required.' }

$buildDir = Join-Path $repoRoot '.build'
if ([System.IO.Directory]::Exists($buildDir)) { [System.IO.Directory]::Delete($buildDir, $true) }
$appOut = Join-Path $buildDir 'app'
$setupOut = Join-Path $buildDir 'setup'
$payloadDir = Join-Path $repoRoot 'src\PhotoPdfPrint.Setup\Payload'
foreach ($d in @($appOut, $setupOut, $payloadDir)) {
    [void][System.IO.Directory]::CreateDirectory($d)
}

Write-Host "==> Publishing PhotoPdfPrint $Version"
& dotnet publish (Join-Path $repoRoot 'src\PhotoPdfPrint\PhotoPdfPrint.csproj') -c $Configuration -r win-x64 --self-contained false -p:PublishSingleFile=true ("-p:Version=" + $Version) -o $appOut --nologo -v q
if ($LASTEXITCODE -ne 0) { throw "dotnet publish (app) failed with exit code $LASTEXITCODE" }
$appExe = Join-Path $appOut 'PhotoPdfPrint.exe'
if (-not (Test-Path -LiteralPath $appExe)) { throw "app publish did not produce $appExe" }

Write-Host '==> Compressing payload'
Add-Type -AssemblyName System.IO.Compression
$gzPath = Join-Path $payloadDir 'PhotoPdfPrint.exe.gz'
$in = [System.IO.File]::OpenRead($appExe)
$out = [System.IO.File]::Create($gzPath)
$gz = New-Object System.IO.Compression.GZipStream($out, [System.IO.Compression.CompressionLevel]::Optimal)
try { $in.CopyTo($gz) } finally { $gz.Dispose(); $out.Dispose(); $in.Dispose() }
Write-Host ("    payload: {0:N0} bytes compressed from {1:N0} bytes" -f (Get-Item -LiteralPath $gzPath).Length, (Get-Item -LiteralPath $appExe).Length)

Write-Host '==> Publishing PhotoPdfPrintSetup installer'
& dotnet publish (Join-Path $repoRoot 'src\PhotoPdfPrint.Setup\PhotoPdfPrint.Setup.csproj') -c $Configuration -r win-x64 --self-contained false -p:PublishSingleFile=true ("-p:Version=" + $Version) -o $setupOut --nologo -v q
if ($LASTEXITCODE -ne 0) { throw "dotnet publish (setup) failed with exit code $LASTEXITCODE" }
$setupExe = Join-Path $setupOut 'PhotoPdfPrintSetup.exe'
if (-not (Test-Path -LiteralPath $setupExe)) { throw "setup publish did not produce $setupExe" }

Write-Host '==> Assembling dist'
if ([System.IO.Directory]::Exists($OutputDir)) { [System.IO.Directory]::Delete($OutputDir, $true) }
[void][System.IO.Directory]::CreateDirectory($OutputDir)
Copy-Item -LiteralPath $setupExe -Destination (Join-Path $OutputDir 'PhotoPdfPrintSetup.exe') -Force
Copy-Item -LiteralPath $setupExe -Destination (Join-Path $OutputDir ("PhotoPdfPrint-Setup-" + $Version + ".exe")) -Force
$readme = Join-Path $repoRoot 'README.md'
if (Test-Path -LiteralPath $readme) { Copy-Item -LiteralPath $readme -Destination (Join-Path $OutputDir 'README.md') -Force }

if ([System.IO.Directory]::Exists($buildDir)) { [System.IO.Directory]::Delete($buildDir, $true) }

Write-Host ''
Write-Host ("Done. Output: " + $OutputDir)
Get-ChildItem -LiteralPath $OutputDir | ForEach-Object { Write-Host ("  {0}  ({1:N0} bytes)" -f $_.Name, $_.Length) }
