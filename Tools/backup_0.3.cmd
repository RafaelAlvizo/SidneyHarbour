@echo off
cd /d "%~dp0.."
echo Backing up Sidney Harbor 0.3.0 before the 0.4 upgrade...
powershell -NoProfile -ExecutionPolicy Bypass -Command "Compress-Archive -Path Assets,Tools,ProjectSettings,Packages,README.md,ATTRIBUTIONS.md -DestinationPath ..\Backups\Harbor-0.3.0-source.zip -Force; git --version *>$null; if($?){git add -A *>$null; git commit -q -m \"Snapshot before 0.4 upgrade\" *>$null}; Set-Content Reports\backup-0.3.txt (Get-Item ..\Backups\Harbor-0.3.0-source.zip).Length"
echo Done.
timeout /t 3 >nul
