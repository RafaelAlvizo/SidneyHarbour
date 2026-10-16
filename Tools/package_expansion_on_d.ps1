$ErrorActionPreference = 'Stop'
$projectRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$taskTemp = Join-Path $projectRoot 'LocalToolData/Temp'
New-Item -ItemType Directory -Force -Path $taskTemp | Out-Null
$env:TEMP = $env:TMP = $taskTemp
$buildDir = Join-Path $projectRoot 'Builds/Windows'
$audit = Join-Path $projectRoot 'Reports/Sidney/ExpansionAudit/checks.txt'
if (!(Select-String -LiteralPath $audit -Pattern '^RESULT PASS failures=0 errors=0$' -Quiet)) { throw 'Run the passing gameplay audit before packaging.' }
Copy-Item -LiteralPath (Join-Path $projectRoot 'ATTRIBUTIONS.md') -Destination $buildDir -Force
Copy-Item -LiteralPath (Join-Path $projectRoot 'README.md') -Destination $buildDir -Force
$launcher = @'
@echo off
cd /d "%~dp0"
if not exist "RuntimeData\Temp" mkdir "RuntimeData\Temp"
if not exist "RuntimeData\Logs" mkdir "RuntimeData\Logs"
set "TEMP=%~dp0RuntimeData\Temp"
set "TMP=%~dp0RuntimeData\Temp"
start "" "SidneyHarbor.exe" -logFile "%~dp0RuntimeData\Logs\player.log" -crash-report-folder "%~dp0RuntimeData\Logs"
'@
Set-Content -LiteralPath (Join-Path $buildDir 'Play.cmd') -Value $launcher -Encoding ascii
$archive = Join-Path $projectRoot 'Builds/SidneyHarbor-Meshy-Town-Windows.zip'
$sevenZip = Join-Path $projectRoot '../Toolchain/7zip/7z.exe'
Push-Location $buildDir
try {
    & $sevenZip a -tzip -mx=5 -mmt=2 ('-w'+$taskTemp) $archive '*' '-xr!UserData' '-xr!RuntimeData' '-xr!*_BackUpThisFolder_ButDontShipItWithYourGame' '-xr!*_BurstDebugInformation_DoNotShip'
    if ($LASTEXITCODE -ne 0) { throw 'ZIP creation failed.' }
    & $sevenZip t $archive
    if ($LASTEXITCODE -ne 0) { throw 'ZIP integrity test failed.' }
} finally { Pop-Location }
Get-Item -LiteralPath $archive | Select-Object FullName,Length,LastWriteTime
