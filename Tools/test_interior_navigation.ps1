param([int]$TimeoutSeconds = 300, [switch]$ReplayCurrentSave, [string]$ReplaySave)
$ErrorActionPreference = 'Stop'
$projectRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$report = Join-Path $projectRoot 'Reports/Sidney/InteriorNavigation'
$cache = Join-Path $projectRoot 'LocalToolData/InteriorNavigation'
$save = Join-Path $cache ('Save-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
foreach ($path in @($report, $cache, $save)) { New-Item -ItemType Directory -Force -Path $path | Out-Null }
if ($ReplaySave) { $ReplayCurrentSave = $true }
if ($ReplayCurrentSave) {
    $from = if ($ReplaySave) { $ReplaySave } else { Join-Path $projectRoot 'Builds/Windows/UserData' }
    foreach ($file in @('sidney_save.json', 'sidney_settings.json')) {
        Copy-Item -LiteralPath (Join-Path $from $file) -Destination (Join-Path $save $file)
    }
}
$env:TEMP = $env:TMP = $cache
$arguments = @('-sidneyInteriorNavigationAudit', ('"' + $report + '"'), '-sidneySaveDir', ('"' + $save + '"'),
    '-force-d3d11', '-screen-width', '960', '-screen-height', '540', '-screen-fullscreen', '0',
    '-logFile', ('"' + (Join-Path $report 'player.log') + '"'), '-crash-report-folder', ('"' + $cache + '"'))
if ($ReplayCurrentSave) { $arguments += @('-sidneyReplayStuck', '1') }
$started = Get-Date
$process = Start-Process -FilePath (Join-Path $projectRoot 'Builds/Windows/SidneyHarbor.exe') -ArgumentList $arguments -WindowStyle Hidden -PassThru
if (!$process.WaitForExit($TimeoutSeconds * 1000)) { Stop-Process -Id $process.Id; throw 'Interior navigation audit timed out.' }
$result = Join-Path $report 'checks.txt'
if (!(Test-Path -LiteralPath $result) -or (Get-Item -LiteralPath $result).LastWriteTime -lt $started) { throw 'No fresh navigation test report.' }
Get-Content -LiteralPath $result
if ($process.ExitCode -ne 0 -or !(Select-String -LiteralPath $result -Pattern '^RESULT PASS failures=0 errors=0$' -Quiet)) { exit 1 }
exit 0
