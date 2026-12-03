@echo off
pwsh -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\run-web.ps1" %*
exit /b %errorlevel%
