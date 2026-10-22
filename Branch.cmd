@echo off
cd /d "%~dp0"
echo Update.cmd always builds SidneyHarbourMain.
echo Branch.cmd builds the branch you pick (Enter = this working tree).
echo Close Unity first. A build often takes several minutes.
echo.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Tools\branch.ps1" %*
echo.
if errorlevel 1 (
    echo Branch build failed.
) else (
    echo Play.cmd is opening that build.
)
pause
