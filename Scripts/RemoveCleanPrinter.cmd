@echo off
rem Double-click to run. Asks for Administrator rights (UAC). The .ps1 waits for a key at the end, so there is no pause here.
cd /d "%~dp0"
net session >nul 2>&1
if not "%errorlevel%"=="0" (
    echo Requesting Administrator rights...
    powershell.exe -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
    exit /b
)
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0RemoveCleanPrinter.ps1" %*
set RC=%errorlevel%
exit /b %RC%
