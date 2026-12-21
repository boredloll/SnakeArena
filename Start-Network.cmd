@echo off
setlocal
cd /d "%~dp0"
set "client=SnakeArena.WinForms\bin\Release\net9.0-windows\SnakeArena.WinForms.exe"
set "server=SnakeArena.Server\bin\Release\net9.0\SnakeArena.Server.exe"
if exist "client\SnakeArena.WinForms.exe" set "client=client\SnakeArena.WinForms.exe"
if exist "server\SnakeArena.Server.exe" set "server=server\SnakeArena.Server.exe"
if not exist "%client%" goto missing
if not exist "%server%" goto missing
echo Snake Arena - two local clients and server at http://127.0.0.1:5055
echo Leave this window open while playing. Press Ctrl+C to stop the server.
start "" "%client%" --online 1
start "" "%client%" --online 2
"%server%" --urls http://127.0.0.1:5055 --ResultsPath "%LOCALAPPDATA%\SnakeArena\ServerResults"
if errorlevel 1 pause
exit /b
:missing
echo Build the solution in Release mode or extract the entire Windows archive.
pause
exit /b 1
