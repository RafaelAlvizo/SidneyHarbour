@echo off
setlocal EnableDelayedExpansion
cd /d "%~dp0.."
title Sidney Harbor build helper - close this window to stop
if not exist Reports\Sidney mkdir Reports\Sidney
echo Sidney Harbor build helper is running.
echo It waits for build requests from Claude (Reports\Sidney\request.txt).
echo Close this window when you no longer need it.
echo.
:loop
if exist "Reports\Sidney\request.txt" (
  set "KIND=" & set "ARG="
  for /f "usebackq tokens=1,* delims= " %%a in ("Reports\Sidney\request.txt") do ( set "KIND=%%a" & set "ARG=%%b" )
  del /q "Reports\Sidney\request.txt"
  del /q "Reports\Sidney\done.txt" 2>nul
  echo [!time!] !KIND! !ARG!
  if /i "!KIND!"=="unity" (
    "D:\WORK\VIDEOGAMES\SidneyHarbor\Toolchain\UnityPortable\Editor\Unity.exe" -batchmode -quit -force-d3d11 --burst-disable-compilation -projectPath "%CD%" -executeMethod !ARG! -logFile "%CD%\Reports\Sidney\unity-last.log"
    echo !ARG! !ERRORLEVEL! > "Reports\Sidney\done.txt"
  )
  if /i "!KIND!"=="play" (
    start "" /wait "Builds\Windows\SidneyHarbor.exe" -screen-width 1600 -screen-height 900 -screen-fullscreen 0 !ARG!
    echo play !ERRORLEVEL! > "Reports\Sidney\done.txt"
  )
  echo [!time!] finished
)
timeout /t 4 /nobreak >nul
goto loop
