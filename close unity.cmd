@echo off
echo Closing Unity processes...
echo.

call :kill Unity.exe
call :kill "Unity Hub.exe"
call :kill UnityCrashHandler64.exe
call :kill UnityShaderCompiler.exe
call :kill Unity.Licensing.Client.exe

echo.
echo Unity is closed.
echo If Git is asking "Should I try again?", switch to that window and press y.
echo If that prompt is already gone, run Update.cmd again.
echo.
pause
exit /b 0

:kill
taskkill /F /T /IM "%~1" >nul 2>&1
if errorlevel 1 (
    echo %~1 was not running.
) else (
    echo Closed %~1.
)
exit /b 0
