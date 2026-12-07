@echo off
if not "%~1"=="child" (
    start "Widgets" cmd /k call "%~f0" child
    exit /b
)
title Widgets (запуск без установки)

set "DOTNET=dotnet"
where dotnet >nul 2>&1
if errorlevel 1 if exist "%ProgramFiles%\dotnet\dotnet.exe" set "DOTNET=%ProgramFiles%\dotnet\dotnet.exe"

if not exist "%~dp0Widgets.csproj" goto :nosrc

echo Запускаю без установки. Не закрывай это окно, пока пользуешься виджетами.
cd /d "%~dp0"
"%DOTNET%" run -c Release
if errorlevel 1 pause
exit /b

:nosrc
echo.
echo Не вижу файл Widgets.csproj рядом с Run.bat. Сначала распакуй архив целиком.
pause
exit /b 1
