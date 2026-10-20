@echo off
cd /d "%~dp0"
if exist "Build\Sidney Harbour.exe" (
    if not exist "LocalToolData\PlayerTemp" mkdir "LocalToolData\PlayerTemp"
    if not exist "LocalToolData\PlayerLogs" mkdir "LocalToolData\PlayerLogs"
    set "TEMP=%~dp0LocalToolData\PlayerTemp"
    set "TMP=%~dp0LocalToolData\PlayerTemp"
    start "" /d "%~dp0Build" "%~dp0Build\Sidney Harbour.exe" -logFile "%~dp0LocalToolData\PlayerLogs\player.log" -crash-report-folder "%~dp0LocalToolData\PlayerLogs"
) else (
    echo No se encontro el ejecutable "Build\Sidney Harbour.exe".
    pause
)
