@echo off
setlocal
cd /d "%~dp0"
chcp 65001 >nul
set "server=server\SnakeArena.Server.exe"
if not exist "%server%" set "server=SnakeArena.Server\bin\Release\net10.0\SnakeArena.Server.exe"
if not exist "%server%" (
    echo Не найден сервер. Распакуйте архив целиком или соберите проект в Release.
    pause
    exit /b 1
)
"%server%" --lan true --ResultsPath "%LOCALAPPDATA%\SnakeArena\ServerResults"
if errorlevel 1 (
    pause
    exit /b 1
)
