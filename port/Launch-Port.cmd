@echo off
rem Suspicion VI GTA VI port launcher.
rem Detects the GPU vendor (Launch-Port.ps1): NVIDIA -> Classic, AMD/Intel -> Native.
rem All arguments are forwarded to Suspect-Launcher.exe (e.g. --plan, --play, --settings ...).
setlocal
set "PS=powershell"
where pwsh >nul 2>nul
if not errorlevel 1 set "PS=pwsh"
"%PS%" -NoProfile -ExecutionPolicy Bypass -File "%~dp0Launch-Port.ps1" %*
exit /b %ERRORLEVEL%
