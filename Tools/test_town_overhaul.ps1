param(
    [ValidateSet('before','after','traffic','housing','regression','smoke','acceptance')][string]$Stage = 'after',
    [int]$TrafficSeconds = 600
)
$ErrorActionPreference = 'Stop'
if ($Stage -in @('smoke','acceptance')) {
    $failed = @()
    $trials = @('after','housing','traffic')
    $duration = 60
    if ($Stage -eq 'acceptance') { $trials += 'regression'; $duration = $TrafficSeconds }
    foreach ($trial in $trials) {
        & powershell -NoProfile -File $PSCommandPath -Stage $trial -TrafficSeconds $duration
        if ($LASTEXITCODE -ne 0) { $failed += $trial }
    }
    if ($failed.Count -gt 0) { Write-Output ('Failed gameplay checks: ' + ($failed -join ', ')); exit 1 }
    exit 0
}
$projectRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$taskCache = Join-Path $projectRoot 'LocalToolData'
$env:TEMP = $env:TMP = Join-Path $taskCache 'Temp'
$env:LOCALAPPDATA = Join-Path $taskCache 'LocalAppData'
$env:APPDATA = Join-Path $taskCache 'AppData'
$report = Join-Path $projectRoot ('Reports/Sidney/TownOverhaul/' + $Stage)
New-Item -ItemType Directory -Path $report -Force | Out-Null
$save = Join-Path $report ('TestSave-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
$log = Join-Path $report 'player.log'
$flags = switch ($Stage) {
    'traffic' { @('-sidneyTrafficAudit','-sidneyTrafficSeconds', "$TrafficSeconds") }
    'housing' { @('-sidneyNeighborhoodAudit') }
    'regression' { @('-sidneyUpdate2Test') }
    default { @('-sidneyTownBaseline','-sidneyBaselineStage', $Stage) }
}
$args = @($flags) + @('-sidneySaveDir', ('"' + $save + '"'), '-force-d3d11',
    '-screen-width','1600','-screen-height','900','-screen-fullscreen','0',
    '-logFile',('"' + $log + '"'), '-crash-report-folder',('"' + (Join-Path $taskCache 'Crashes') + '"'))
$started = Get-Date
$process = Start-Process -FilePath (Join-Path $projectRoot 'Builds/Windows/SidneyHarbor.exe') -ArgumentList $args -WindowStyle Hidden -PassThru
$deadline = (Get-Date).AddMinutes(18)
while (!$process.HasExited -and (Get-Date) -lt $deadline) { Start-Sleep -Seconds 1; $process.Refresh() }
if (!$process.HasExited) { Stop-Process -Id $process.Id; throw "Town $Stage test timed out. See $log" }
$process.WaitForExit()
if ($process.ExitCode -ne 0) { throw "Town $Stage failed with exit $($process.ExitCode). See $log" }
$result = if ($Stage -eq 'regression') { Join-Path $projectRoot 'Reports/Sidney/Update2Audit/checks.txt' } else { Join-Path $report 'checks.txt' }
if (!(Test-Path -LiteralPath $result) -or (Get-Item -LiteralPath $result).LastWriteTime -lt $started -or !(Select-String -LiteralPath $result -Pattern '^RESULT PASS' -Quiet)) {
    throw "Town $Stage produced no fresh passing report. See $log"
}
Get-Content -LiteralPath $result
