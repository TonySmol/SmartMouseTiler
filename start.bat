@echo off
setlocal
chcp 65001 >nul

:: 1. Проверяем, запущен ли скрипт УЖЕ с правами администратора
net session >nul 2>&1
if %errorlevel%==0 goto :RUN

:: 2. Если не админ — проверяем, есть ли у учетки права админа вообще (дома vs работа)
whoami /groups | find "S-1-5-32-544" >nul 2>&1
if %errorlevel%==0 (
    :: Дома (права есть): перезапускаем этот батник от админа (скрыто) через PowerShell
    powershell.exe -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs -WindowStyle Hidden"
    exit /b
)

:RUN
:: 3. Штатный запуск (дома пойдет от админа, на работе — от обычного юзера)
set "SMT_HOME=%~dp0"
set "PS1=%~dp0script.ps1"
set "EXE=%~dp0SmartMouseTiler.exe"
set "PSARGS=-NoProfile -ExecutionPolicy Bypass -STA -WindowStyle Hidden"

if exist "%EXE%" (
    start "" "%EXE%"
    if errorlevel 1 goto :PS1
    goto :DONE
)

:PS1
if not exist "%PS1%" (
    echo [ОШИБКА] Нет ни SmartMouseTiler.exe, ни script.ps1 рядом со start.bat
    pause
    exit /b 1
)
start "" powershell.exe %PSARGS% -File "%PS1%"

:DONE
endlocal
