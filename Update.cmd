@echo off
cd /d "%~dp0"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Tools\update.ps1" %*
echo.
if errorlevel 1 (
    echo Update failed.
) else (
    echo You can double-click Play.cmd.
)
pause
