$ErrorActionPreference = 'Stop'
$projectRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$taskCache = Join-Path $projectRoot 'LocalToolData'
foreach ($folder in @('Temp','LocalAppData','AppData','Crashes')) {
    New-Item -ItemType Directory -Force -Path (Join-Path $taskCache $folder) | Out-Null
}
$env:TEMP = $env:TMP = Join-Path $taskCache 'Temp'
$env:LOCALAPPDATA = Join-Path $taskCache 'LocalAppData'
$env:APPDATA = Join-Path $taskCache 'AppData'
$reportDir = Join-Path $projectRoot 'Reports/Sidney/ExpansionAudit'
New-Item -ItemType Directory -Force -Path $reportDir | Out-Null
$logPath = Join-Path $reportDir 'player.log'
$playerArgs = @('-sidneyExpansionAudit','-force-d3d11','-screen-width','1600','-screen-height','900','-screen-fullscreen','0',
    '-logFile',('"' + $logPath + '"'),'-crash-report-folder',('"' + (Join-Path $taskCache 'Crashes') + '"'))
$started = Get-Date
$process = Start-Process -FilePath (Join-Path $projectRoot 'Builds/Windows/SidneyHarbor.exe') -ArgumentList $playerArgs -WindowStyle Hidden -PassThru
$deadline = (Get-Date).AddMinutes(4)
while (!$process.HasExited -and (Get-Date) -lt $deadline) { Start-Sleep -Seconds 1; $process.Refresh() }
if (!$process.HasExited) { Stop-Process -Id $process.Id; throw "Expansion audit timed out; see $logPath" }
$process.WaitForExit()
$reportPath = Join-Path $reportDir 'checks.txt'
if ($process.ExitCode -ne 0) { throw "Expansion audit failed ($($process.ExitCode)); see $logPath" }
if (!(Test-Path $reportPath) -or (Get-Item $reportPath).LastWriteTime -lt $started -or !(Select-String -LiteralPath $reportPath -Pattern '^RESULT PASS failures=0 errors=0$' -Quiet)) {
    throw "Expansion audit did not produce a fresh passing report: $reportPath"
}
Get-Content $reportPath
