@echo off
rem Wrapper for PullAndPublish.ps1 (git pull, delete obsolete files, then build into ..\Publish).
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0PullAndPublish.ps1" %*
set RC=%errorlevel%
exit /b %RC%
