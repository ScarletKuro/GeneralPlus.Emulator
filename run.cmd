@echo off
dotnet build "%~dp0src\GeneralPlus.Desktop" -c Release --nologo
if errorlevel 1 exit /b %errorlevel%
dotnet "%~dp0src\GeneralPlus.Desktop\bin\Release\net10.0-windows\GeneralPlus.Desktop.dll" %*
exit /b %errorlevel%
