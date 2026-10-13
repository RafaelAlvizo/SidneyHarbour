@echo off
cd /d "%~dp0"
if exist "Builds\Windows\SidneyHarbor.exe" (
    start "" "Builds\Windows\SidneyHarbor.exe"
) else (
    echo The Windows build has not been generated. Run Tools\build_windows.ps1 first.
    pause
)
