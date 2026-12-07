@echo off
if not "%~1"=="child" (
    start "Widgets" cmd /k call "%~f0" child
    exit /b
)
title Удаление Widgets
set "INSTALL=%LOCALAPPDATA%\Programs\Widgets"

echo Закрываю виджеты...
taskkill /im Widgets.exe /f >nul 2>&1
timeout /t 1 /nobreak >nul

echo Убираю из автозагрузки и удаляю ярлыки...
reg delete "HKCU\Software\Microsoft\Windows\CurrentVersion\Run" /v Widgets /f >nul 2>&1
powershell -NoProfile -ExecutionPolicy Bypass -Command "foreach($d in @([Environment]::GetFolderPath('Desktop'),[Environment]::GetFolderPath('Programs'))){ Remove-Item (Join-Path $d 'Widgets.lnk') -ErrorAction SilentlyContinue }"

echo Удаляю программу...
rd /s /q "%INSTALL%" 2>nul

choice /c YN /m "Удалить также настройки, заметки и задачи (Y - да, N - нет)"
if errorlevel 2 goto :done
rd /s /q "%APPDATA%\Widgets" 2>nul

:done
echo.
echo Готово, Widgets удалён.
pause
exit
