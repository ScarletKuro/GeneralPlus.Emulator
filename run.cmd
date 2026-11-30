@echo off
dotnet build "%~dp0GeneralPlus.Desktop" -c Release --nologo
if errorlevel 1 exit /b %errorlevel%
dotnet "%~dp0GeneralPlus.Desktop\bin\Release\net10.0-windows\GeneralPlus.Desktop.dll" %*
exit /b %errorlevel%
