@echo off
setlocal EnableExtensions
cd /d "%~dp0"
title Sidney Harbour

REM Sidney Harbour launcher.
REM   Global.cmd         this menu. Double-click it. No personal drive letters.
REM   Tools\global.ps1   the actions behind each number.
REM   global fix.txt     prompt for Codex when Unity's path differs on a PC.
REM   global.local.txt   optional UNITY_PATH= for this PC only. Git ignores *.local.txt.
REM
REM Automatic checks this PC, fast-forwards SidneyHarbourMain, rebuilds locally, then plays.
REM Manual is one number at a time.
REM Git is reported. It is not repaired: no stash, reset, merge, rebase, or discard.
REM New Windows builds stay in this folder's Builds\Windows.

where powershell >nul 2>&1
if errorlevel 1 (
    echo PowerShell was not found. Global.cmd needs it for Unity and git checks.
    pause
    exit /b 1
)
if not exist "%~dp0Tools\global.ps1" (
    echo Tools\global.ps1 is missing, so the menu has no actions to run.
    pause
    exit /b 1
)

REM ANSI colour. The rest of the file is plain ASCII so any PC can read it.
set "ESC="
for /F "delims=" %%A in ('powershell -NoProfile -Command "[char]27"') do set "ESC=%%A"
mode con: cols=100 lines=64 >nul 2>&1

:main
cls
call :art
echo.
echo %ESC%[97m  Choose how to work%ESC%[0m
echo.
echo %ESC%[96m    1%ESC%[0m   Automatic
echo          Fast-forward SidneyHarbourMain when git allows it, rebuild the
echo          local game when that exe is older than the commit, then open it.
echo          A rebuild deletes Library\PlayerDataCache first, so Unity packs
echo          the town again instead of reusing the previous scene.
echo.
echo %ESC%[96m    2%ESC%[0m   Manual
echo          Show every step and wait. Only the number you press will run.
echo.
echo %ESC%[96m    0%ESC%[0m   Exit
echo          Close this window. A build already in Builds\Windows stays there.
echo.
echo %ESC%[90m  The new build is written only to Builds\Windows in this folder.
echo   It is not uploaded and it is not copied onto anyone else's machine.
echo   Git problems are explained. They are not auto-fixed.%ESC%[0m
echo.
echo %ESC%[90m  Press a number. You do not need Enter.%ESC%[0m
choice /c 120 /n /m "  Number: "
if errorlevel 3 goto leave
if errorlevel 2 goto manual
goto auto

:auto
cls
call :titlebar
echo.
echo %ESC%[97m  AUTOMATIC%ESC%[0m
echo.
echo   What will happen, in order:
echo %ESC%[96m    1%ESC%[0m  Find Unity. This project must not be open in the editor.
echo %ESC%[96m    2%ESC%[0m  Read git. If you have uncommitted work, or later the
echo         fast-forward cannot happen, the run stops and explains why.
echo %ESC%[96m    3%ESC%[0m  Fast-forward SidneyHarbourMain, then rebuild Builds\Windows
echo         here when the local exe is older than that commit.
echo         Before the rebuild, Global deletes Library\PlayerDataCache.
echo         Without that, Unity can report success and still ship the old town.
echo         The exe date can stay old. The new world is in SidneyHarbor_Data.
echo %ESC%[96m    4%ESC%[0m  If that finished, open this folder's SidneyHarbor.exe.
echo.
echo   This run will not:
echo     close Unity, stash, reset, merge, rebase, commit, push, or discard files.
echo.
echo %ESC%[90m  Press C to cancel. Press S, or wait 3 seconds, to start.%ESC%[0m
choice /c SC /n /t 3 /d S /m "  S starts, C cancels: "
if errorlevel 2 goto main
call :run Automatic
goto main

:manual
cls
call :titlebar
echo.
echo %ESC%[97m  MANUAL%ESC%[0m%ESC%[90m    one number, one step%ESC%[0m
echo.
echo %ESC%[96m    1%ESC%[0m   Status
echo          Branch, uncommitted files, whether Unity is open, and the local exe.
echo          Read only. Nothing is pulled, built, or closed.
echo.
echo %ESC%[96m    2%ESC%[0m   Close Unity
echo          Force-closes the editor, Hub, crash handler, shader compiler, and licensing client.
echo          Asks again first. Unsaved editor work is lost. Git files stay.
echo.
echo %ESC%[96m    3%ESC%[0m   Update main
echo          Fast-forward SidneyHarbourMain. No merge or discard.
echo          Rebuilds Builds\Windows here when the exe is older than the commit,
echo          after deleting Library\PlayerDataCache so the town is repacked.
echo.
echo %ESC%[96m    4%ESC%[0m   Build this tree
echo          Packages the files on disk now, including uncommitted work.
echo          Does not pull or switch branch. Deletes PlayerDataCache first,
echo          then writes only this folder's Builds\Windows.
echo.
echo %ESC%[96m    B%ESC%[0m   Build a branch
echo          Updates from origin, then lists only branches that exist there now.
echo          Pick any teammate's current branch. Global checks it out, fast-forwards,
echo          builds it into this folder's Builds\Windows, then opens it.
echo          Old branches kept only on this PC stay hidden and are not deleted.
echo          Switching stops if you have uncommitted files. Nothing is uploaded.
echo.
echo %ESC%[96m    5%ESC%[0m   Play local build
echo          Starts Builds\Windows\SidneyHarbor.exe from this folder.
echo          Does not pull, build, or search for someone else's copy.
echo.
echo %ESC%[96m    6%ESC%[0m   Open in Unity
echo          Opens this project in the Unity found on this PC.
echo          Stops if this project is already open in the editor.
echo.
echo %ESC%[96m    7%ESC%[0m   Unity paths
echo          Shows each place Global looked for Unity.exe, and whether it
echo          found 6000.6.4f1. Explains global.local.txt for this PC only.
echo.
echo %ESC%[96m    8%ESC%[0m   Codex path note
echo          Prints global fix.txt. Reading it changes nothing.
echo          Give that file to Codex when Unity lives on a different path.
echo.
echo %ESC%[96m    9%ESC%[0m   Back
echo          Return to Automatic or Manual. No build is started.
echo.
echo %ESC%[96m    0%ESC%[0m   Exit
echo          Close this window. The local build stays in Builds\Windows.
echo.
echo %ESC%[90m  A rebuild watches SidneyHarbor_Data. The exe date can stay old.
echo   Press a number or B. You do not need Enter.%ESC%[0m
echo.
choice /c 1234567890B /n /m "  Number or B: "
if errorlevel 255 goto leave
if errorlevel 11 goto manBranch
if errorlevel 10 goto leave
if errorlevel 9 goto main
if errorlevel 8 goto manNote
if errorlevel 7 goto manPaths
if errorlevel 6 goto manOpen
if errorlevel 5 goto manPlay
if errorlevel 4 goto manBuild
if errorlevel 3 goto manUpdate
if errorlevel 2 goto manClose
goto manStatus

:manStatus
call :run Status
goto manual

:manClose
cls
call :titlebar
echo.
echo %ESC%[97m  CLOSE UNITY%ESC%[0m
echo.
echo   This force-closes these programs if they are running:
echo     Unity.exe
echo     Unity Hub.exe
echo     UnityCrashHandler64.exe
echo     UnityShaderCompiler.exe
echo     Unity.Licensing.Client.exe
echo.
echo %ESC%[33m  Unsaved work in the Unity editor will be lost.%ESC%[0m
echo   Git files are not stashed, reset, or discarded.
echo.
choice /c 10 /n /m "  1 closes Unity, 0 goes back: "
if errorlevel 2 goto manual
call :run CloseUnity -Confirm
goto manual

:manUpdate
call :run Update
goto manual

:manBuild
call :run BuildLocal
goto manual

:manBranch
call :run BuildBranch
goto manual

:manPlay
call :run Play
goto manual

:manOpen
call :run OpenUnity
goto manual

:manPaths
call :run Paths
goto manual

:manNote
call :run Note
goto manual

:run
echo.
cd /d "%~dp0"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Tools\global.ps1" -Action %*
if errorlevel 1 (
    echo.
    echo %ESC%[33m  That step stopped. The notes above say why. Git was not repaired.%ESC%[0m
)
echo.
pause
exit /b 0

:leave
cls
call :titlebar
echo.
echo   The harbour is still here when you come back.
echo   Your local build, if you have one, is in Builds\Windows.
echo.
exit /b 0

:art
call :titlebar
echo.
echo %ESC%[93m                               *%ESC%[0m
echo %ESC%[36m                              /+\%ESC%[0m
echo %ESC%[36m                             /+++\%ESC%[0m
echo %ESC%[36m                            ^|  +  ^|%ESC%[0m
echo %ESC%[36m                            ^|=====^|%ESC%[0m
echo %ESC%[36m                           /^|  +  ^|\%ESC%[0m
echo %ESC%[36m                          / ^|  +  ^| \%ESC%[0m
echo %ESC%[36m                         /  ^|=====^|  \%ESC%[0m
echo %ESC%[94m         ~    ~    ~    ~    ^|  +  ^|    ~    ~    ~    ~%ESC%[0m
echo %ESC%[36m  --------------------------------------------------------------------%ESC%[0m
echo %ESC%[97m  A new life by the sea%ESC%[0m
exit /b 0

:titlebar
title Sidney Harbour
echo.
echo %ESC%[96m  SIDNEY HARBOUR%ESC%[0m %ESC%[90m local Windows builds  ^|  git is not repaired%ESC%[0m
echo %ESC%[36m  --------------------------------------------------------------------%ESC%[0m
exit /b 0
