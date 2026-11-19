@echo off
setlocal EnableExtensions
cd /d "%~dp0"
title Sidney Harbour - publish to itch.io

REM Itch.cmd: publish the latest SidneyHarbourMain to itch.io. Double-click it.
REM   Tools\itch.ps1      the steps (checks, update main, next version, build, upload)
REM   Tools\release.ps1   the release build and its safety checks
REM   Docs\RELEASE.md     how it all works
REM It asks once before building. It never commits, pushes to GitHub, or repairs git.

where powershell >nul 2>&1
if errorlevel 1 (
    echo PowerShell was not found. Itch.cmd needs it.
    pause
    exit /b 1
)
if not exist "%~dp0Tools\itch.ps1" (
    echo Tools\itch.ps1 is missing. Are you on SidneyHarbourMain with the latest changes?
    pause
    exit /b 1
)

echo.
echo   SIDNEY HARBOUR  ^|  publish the latest SidneyHarbourMain to itch.io
echo   --------------------------------------------------------------------
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Tools\itch.ps1" %*
set "RESULT=%errorlevel%"
echo.
pause
exit /b %RESULT%
