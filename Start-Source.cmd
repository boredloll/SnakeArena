@echo off
setlocal
cd /d "%~dp0"
dotnet run --project SnakeArena.WinForms
if errorlevel 1 (
  echo Install the .NET 10 SDK for Windows and check the build log above.
  pause
)
