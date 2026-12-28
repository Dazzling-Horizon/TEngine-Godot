@echo off
setlocal
dotnet run --project "%~dp0..\..\Tools\ConfigExporter\ConfigExporter.csproj" -- %*
set "result=%errorlevel%"
if not defined CI if not defined AI_MODE pause
exit /b %result%
