@echo off
cd /d "%~dp0.."
if not exist Reports\Sidney mkdir Reports\Sidney
echo Running Sidney Harbor pipeline test in Unity (batch mode)... this window closes when done.
del /q Reports\Sidney\pipeline-done.txt 2>nul
"D:\WORK\VIDEOGAMES\SidneyHarbor\Toolchain\UnityPortable\Editor\Unity.exe" -batchmode -quit -force-d3d11 --burst-disable-compilation -projectPath "%CD%" -executeMethod SidneyHarbor.EditorTools.SidneyPipelineTest.Run -logFile "%CD%\Reports\Sidney\unity-pipeline.log"
echo exit %ERRORLEVEL% > Reports\Sidney\pipeline-done.txt
