@echo off
cd /d "%~dp0"
if exist "Builds\Windows\SidneyHarbor.exe" (
    if not exist "LocalToolData\PlayerTemp" mkdir "LocalToolData\PlayerTemp"
    if not exist "LocalToolData\PlayerLogs" mkdir "LocalToolData\PlayerLogs"
    set "TEMP=%~dp0LocalToolData\PlayerTemp"
    set "TMP=%~dp0LocalToolData\PlayerTemp"
    start "" "Builds\Windows\SidneyHarbor.exe" -logFile "%~dp0LocalToolData\PlayerLogs\player.log" -crash-report-folder "%~dp0LocalToolData\PlayerLogs"
) else (
    echo The Windows build has not been generated. Run Tools\build_windows.ps1 first.
    pause
)
