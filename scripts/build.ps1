param(
    [string]$Configuration = 'Release',
    [string]$Version = '1.1.0',
    [string]$OutputDir = ''
)

# Builds the tray app, the UAC bootstrapper and assembles the distributable package:
#   dist\app\PhotoPdfPrint.exe, dist\PhotoPdfPrintSetup.exe, installer scripts, README.md
#   dist\PhotoPdfPrint-<Version>-win-x64.zip

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
if (-not $OutputDir) { $OutputDir = Join-Path $repoRoot 'dist' }
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "Version must look like 1.2.3 (got '$Version')" }
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw 'dotnet SDK 8.0 or newer is required.' }

$buildDir = Join-Path $repoRoot '.build'
if ([System.IO.Directory]::Exists($buildDir)) { [System.IO.Directory]::Delete($buildDir, $true) }
$appOut = Join-Path $buildDir 'app'
$setupOut = Join-Path $buildDir 'setup'
$pkgName = "PhotoPdfPrint-$Version-win-x64"
$pkgDir = Join-Path $buildDir $pkgName
foreach ($d in @($appOut, $setupOut, (Join-Path $pkgDir 'app'))) {
    [void][System.IO.Directory]::CreateDirectory($d)
}

Write-Host "==> Publishing PhotoPdfPrint $Version"
& dotnet publish (Join-Path $repoRoot 'src\PhotoPdfPrint\PhotoPdfPrint.csproj') -c $Configuration -r win-x64 --self-contained false -p:PublishSingleFile=true ("-p:Version=" + $Version) -o $appOut --nologo -v q
if ($LASTEXITCODE -ne 0) { throw "dotnet publish (app) failed with exit code $LASTEXITCODE" }

Write-Host '==> Publishing PhotoPdfPrintSetup bootstrapper'
& dotnet publish (Join-Path $repoRoot 'src\PhotoPdfPrint.Setup\PhotoPdfPrint.Setup.csproj') -c $Configuration -r win-x64 --self-contained false -p:PublishSingleFile=true ("-p:Version=" + $Version) -o $setupOut --nologo -v q
if ($LASTEXITCODE -ne 0) { throw "dotnet publish (setup) failed with exit code $LASTEXITCODE" }

Write-Host '==> Assembling package'
Copy-Item -LiteralPath (Join-Path $appOut 'PhotoPdfPrint.exe') -Destination (Join-Path $pkgDir 'app\PhotoPdfPrint.exe') -Force
Copy-Item -LiteralPath (Join-Path $setupOut 'PhotoPdfPrintSetup.exe') -Destination (Join-Path $pkgDir 'PhotoPdfPrintSetup.exe') -Force
foreach ($f in @('install.ps1', 'uninstall.ps1', 'install.cmd', 'uninstall.cmd')) {
    Copy-Item -LiteralPath (Join-Path $repoRoot ('installer\' + $f)) -Destination (Join-Path $pkgDir $f) -Force
}
Copy-Item -LiteralPath (Join-Path $repoRoot 'README.md') -Destination (Join-Path $pkgDir 'README.md') -Force

# Mirror the package into the output directory (dist\) for local use
if ([System.IO.Directory]::Exists($OutputDir)) { [System.IO.Directory]::Delete($OutputDir, $true) }
[void][System.IO.Directory]::CreateDirectory((Join-Path $OutputDir 'app'))
Copy-Item -Path (Join-Path $pkgDir '*') -Destination $OutputDir -Recurse -Force

$zipPath = Join-Path $OutputDir ($pkgName + '.zip')
Compress-Archive -Path $pkgDir -DestinationPath $zipPath -Force

if ([System.IO.Directory]::Exists($buildDir)) { [System.IO.Directory]::Delete($buildDir, $true) }

Write-Host ''
Write-Host ("Done. Output: " + $OutputDir)
Get-ChildItem -LiteralPath $OutputDir | ForEach-Object {
    if ($_.PSIsContainer) {
        Get-ChildItem -LiteralPath $_.FullName | ForEach-Object { Write-Host ("  {0}\{1}  ({2:N0} bytes)" -f $_.Directory.Name, $_.Name, $_.Length) }
    } else {
        Write-Host ("  {0}  ({1:N0} bytes)" -f $_.Name, $_.Length)
    }
}
