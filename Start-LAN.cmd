@echo off
setlocal
cd /d "%~dp0"
set "server=SnakeArena.Server\bin\Release\net9.0\SnakeArena.Server.exe"
if exist "server\SnakeArena.Server.exe" set "server=server\SnakeArena.Server.exe"
if not exist "%server%" goto missing
"%server%" --lan true --ResultsPath "%LOCALAPPDATA%\SnakeArena\ServerResults"
if errorlevel 1 pause
exit /b
:missing
echo Build the solution in Release mode or extract the entire Windows archive.
pause
exit /b 1
