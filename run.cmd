@echo off
dotnet build "%~dp0src\GeneralPlus.Player" -c Release --nologo
if errorlevel 1 exit /b %errorlevel%
start "" "%~dp0src\GeneralPlus.Player\bin\Release\net11.0\GeneralPlus.exe" %*
