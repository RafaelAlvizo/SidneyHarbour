@echo off
REM Sidney Harbour dev mode (Town Planner): runs the local game build with the developer options.
REM Usage: dev [new ^| load ^<name^> ^| build ^| test ^| houses [test] ^| help]   Guide: Docs\TOWN_PLANNER.md
REM If the build is older than dev mode it is rebuilt once with hidden Unity (close Unity for that).
cd /d "%~dp0"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Tools\dev.ps1" %*
set "DEVCODE=%ERRORLEVEL%"
if not "%DEVCODE%"=="0" if "%~1"=="" pause
exit /b %DEVCODE%
