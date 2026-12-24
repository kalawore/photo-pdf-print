@echo off
setlocal
set "HERE=%~dp0"
"%HERE%PhotoPdfPrintSetup.exe" "%HERE%uninstall.ps1" "%LOCALAPPDATA%" "%USERPROFILE%"
set "RC=%ERRORLEVEL%"
echo.
if "%RC%"=="0" (
  echo [OK] "Photo PDF Print" has been removed.
) else (
  echo [FAILED] exit code %RC%. See "%TEMP%\photopdf_uninstall.log"
)
pause
exit /b %RC%
