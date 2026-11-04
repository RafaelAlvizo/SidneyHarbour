param(
    [string]$Flag = '-sidneyUpdate2Test',
    [string]$ReportDir = 'Reports/Sidney/Update2Audit',
    [string]$ResultFile = 'checks.txt',
    [int]$Minutes = 8,
    [switch]$Visible,
    [string[]]$ExtraArgs = @()
)
# Runs the Windows player with an automated test flag, keeping temp files, logs and crash
# reports on D: (LocalToolData), and checks for a fresh "RESULT PASS" line in the report.
$ErrorActionPreference = 'Stop'
$projectRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$taskCache = Join-Path $projectRoot 'LocalToolData'
foreach ($folder in @('Temp','LocalAppData','AppData','Crashes')) {
    New-Item -ItemType Directory -Force -Path (Join-Path $taskCache $folder) | Out-Null
}
$env:TEMP = $env:TMP = Join-Path $taskCache 'Temp'
$env:LOCALAPPDATA = Join-Path $taskCache 'LocalAppData'
$env:APPDATA = Join-Path $taskCache 'AppData'
$reportPath = Join-Path $projectRoot $ReportDir
New-Item -ItemType Directory -Force -Path $reportPath | Out-Null
$logPath = Join-Path $reportPath 'player.log'
$benchmarkArgs = @()
if ($Flag -eq '-sidneyUpdate2Test' -and '-sidneyUncapped' -notin $ExtraArgs) { $benchmarkArgs = @('-sidneyUncapped') }
$playerArgs = @($Flag) + $benchmarkArgs + @('-force-d3d11','-screen-width','1600','-screen-height','900','-screen-fullscreen','0',
    '-logFile',('"' + $logPath + '"'),'-crash-report-folder',('"' + (Join-Path $taskCache 'Crashes') + '"')) + $ExtraArgs
$started = Get-Date
$style = if ($Visible) { 'Normal' } else { 'Minimized' }
$process = Start-Process -FilePath (Join-Path $projectRoot 'Builds/Windows/SidneyHarbor.exe') -ArgumentList $playerArgs -WindowStyle $style -PassThru
$deadline = (Get-Date).AddMinutes($Minutes)
while (!$process.HasExited -and (Get-Date) -lt $deadline) { Start-Sleep -Seconds 1; $process.Refresh() }
if (!$process.HasExited) { Stop-Process -Id $process.Id; Write-Output "TIMEOUT after $Minutes min; see $logPath"; exit 3 }
$process.WaitForExit()
$result = Join-Path $reportPath $ResultFile
Write-Output "player exit: $($process.ExitCode); log: $logPath"
if (Test-Path $result) {
    if ((Get-Item $result).LastWriteTime -lt $started) { Write-Output "stale report: $result"; exit 4 }
    Get-Content $result
}
else { Write-Output "no report: $result"; exit 5 }
exit $process.ExitCode
