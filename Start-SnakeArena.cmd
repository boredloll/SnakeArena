@echo off
setlocal
cd /d "%~dp0"
set "client=SnakeArena.WinForms\bin\Release\net9.0-windows\SnakeArena.WinForms.exe"
if exist "client\SnakeArena.WinForms.exe" set "client=client\SnakeArena.WinForms.exe"
if not exist "%client%" goto missing
start "" "%client%"
exit /b
:missing
echo Build the solution in Release mode or extract the entire Windows archive.
pause
exit /b 1
