@echo off
rem Wrapper for Publish.ps1 (builds into ..\Publish).
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Publish.ps1" %*
set RC=%errorlevel%
exit /b %RC%
