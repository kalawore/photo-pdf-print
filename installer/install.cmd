@echo off
setlocal
set "HERE=%~dp0"
"%HERE%PhotoPdfPrintSetup.exe" "%HERE%install.ps1" "%LOCALAPPDATA%" "%USERPROFILE%" -NoLaunch
set "RC=%ERRORLEVEL%"
echo.
if not "%RC%"=="0" (
  echo [FAILED] exit code %RC%. See "%LOCALAPPDATA%\PhotoPdfPrint\logs\install.log"
  pause
  exit /b %RC%
)
tasklist /FI "IMAGENAME eq PhotoPdfPrint.exe" 2>nul | find /I "PhotoPdfPrint.exe" >nul
if errorlevel 1 (
  start "" "%LOCALAPPDATA%\Programs\PhotoPdfPrint\PhotoPdfPrint.exe" --first-run
  echo [OK] "Photo PDF Print" has been installed and the settings window is opening.
) else (
  echo [OK] "Photo PDF Print" has been installed.
)
echo Tip: open the settings window from the tray icon or the Start menu shortcut.
pause
exit /b 0
