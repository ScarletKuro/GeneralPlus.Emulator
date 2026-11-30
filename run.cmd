@echo off
dotnet build "%~dp0src\GeneralPlus.Desktop" -c Release --nologo
if errorlevel 1 exit /b %errorlevel%
dotnet "%~dp0artifacts\bin\GeneralPlus.Desktop\release\GeneralPlus.Desktop.dll" %*
exit /b %errorlevel%
