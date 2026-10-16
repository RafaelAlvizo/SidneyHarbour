$ErrorActionPreference = 'Stop'
$projectRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$taskCache = Join-Path $projectRoot 'LocalToolData'
foreach ($folder in @('Temp','LocalAppData','AppData','Crashes')) {
    New-Item -ItemType Directory -Force -Path (Join-Path $taskCache $folder) | Out-Null
}
$env:TEMP = $env:TMP = Join-Path $taskCache 'Temp'
$env:LOCALAPPDATA = Join-Path $taskCache 'LocalAppData'
$env:APPDATA = Join-Path $taskCache 'AppData'
$logPath = Join-Path $projectRoot 'Reports/Sidney/TexturedHero/player-audit.log'
$playerArgs = @('-sidneyImportedHeroAudit','-force-d3d11','-screen-width','1600',
    '-screen-height','900','-screen-fullscreen','0',
    '-logFile',('"' + $logPath + '"'),'-crash-report-folder',('"' + (Join-Path $taskCache 'Crashes') + '"'))
# This audit flag routes both save data and screenshots into the project's Reports folder.
$started = Get-Date
$process = Start-Process -FilePath (Join-Path $projectRoot 'Builds/Windows/SidneyHarbor.exe') `
    -ArgumentList $playerArgs -WindowStyle Hidden -PassThru -Wait
$reportPath = Join-Path $projectRoot 'Reports/Sidney/ImportedHeroAudit/character-checks.txt'
if ($process.ExitCode -ne 0) { throw "Character audit failed ($($process.ExitCode)); see $logPath" }
if (!(Test-Path $reportPath) -or (Get-Item $reportPath).LastWriteTime -lt $started `
    -or !(Select-String -LiteralPath $reportPath -Pattern '^RESULT PASS failures=0 errors=0$' -Quiet)) {
    throw "Character audit did not produce a fresh passing report: $reportPath"
}
Get-Content $reportPath
