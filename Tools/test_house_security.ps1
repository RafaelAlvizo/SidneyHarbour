param([string]$Exe = '')
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
if (-not $Exe) { $Exe = Join-Path $repo 'LocalToolData/HouseSecurity/Player/SidneyHarbor.exe' }
$run = Join-Path $repo ('LocalToolData/HouseSecurity/run-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
New-Item -ItemType Directory -Force -Path $run | Out-Null
Set-Content -LiteralPath (Join-Path $repo 'LocalToolData/HouseSecurity/latest.txt') -Value $run
$owned = [System.Collections.Generic.List[System.Diagnostics.Process]]::new()
function Start-Copy([string]$Role, [string]$SaveRole, [bool]$HostSession) {
    $save = Join-Path $run ('save-' + $SaveRole)
    New-Item -ItemType Directory -Force -Path $save | Out-Null
    $settings = Join-Path $save 'sidney_settings.json'
    if (-not (Test-Path -LiteralPath $settings)) {
        Set-Content -LiteralPath $settings -Encoding ascii -Value '{"quality":0,"fps":30,"voiceOn":false}'
    }
    $argsList = @('-force-d3d11','-screen-fullscreen','0','-screen-width','1024','-screen-height','768',
        '-sidneySaveDir',('"'+$save+'"'),'-sidneyHouseAudit',$Role,'-sidneyHouseAuditOut',('"'+$run+'"'),
        '-sidneyOnlineName',@{host='Owner';visitor='Visitor';outsider='Other visitor';rejoin='Visitor';restart='Owner'}[$Role],
        '-logFile',('"'+(Join-Path $run ($Role+'.log'))+'"'))
    if ($HostSession) { $argsList += @('-sidneyOnlineHostLan','7801','-sidneyOnlineListen','127.0.0.1') }
    else { $argsList += @('-sidneyOnlineJoinLan','127.0.0.1:7801') }
    # Quote the one display name containing a space.
    $argsList = $argsList | ForEach-Object { if ($_ -eq 'Other visitor') {'"Other visitor"'} else {$_} }
    $p = Start-Process -FilePath $Exe -ArgumentList $argsList -WindowStyle Hidden -PassThru
    $owned.Add($p); Write-Host ($Role + ' pid=' + $p.Id); return $p
}
function Wait-Signal([string]$Name, [int]$Seconds=180) {
    $until = [DateTime]::UtcNow.AddSeconds($Seconds)
    while (-not (Test-Path -LiteralPath (Join-Path $run $Name))) {
        foreach ($p in $owned) {
            if ($p.HasExited -and $p.ExitCode -ne 0) { throw ('Test process failed: ' + $p.Id + '; inspect ' + $run) }
        }
        if ([DateTime]::UtcNow -gt $until) { throw ('Timeout waiting for ' + $Name) }
        Start-Sleep -Milliseconds 500
    }
}
try {
    $hostCopy = Start-Copy 'host' 'host' $true
    Wait-Signal 'seed-ready' 150
    foreach ($role in @('visitor','outsider')) {
        $save = Join-Path $run ('save-' + $role)
        New-Item -ItemType Directory -Force -Path $save | Out-Null
        Copy-Item -LiteralPath (Join-Path $run 'save-host/sidney_save.json') -Destination (Join-Path $save 'sidney_save.json')
    }
    $visitorCopy = Start-Copy 'visitor' 'visitor' $false
    $otherCopy = Start-Copy 'outsider' 'outsider' $false
    Wait-Signal 'ready-rejoin' 360
    if (-not $visitorCopy.WaitForExit(20000)) { throw 'Visitor did not finish.' }
    $rejoinCopy = Start-Copy 'rejoin' 'visitor' $false
    Wait-Signal 'host-done' 240
    foreach ($p in @($hostCopy,$otherCopy,$rejoinCopy)) {
        if (-not $p.WaitForExit(45000)) { throw ('Copy did not finish: ' + $p.Id) }
        if ($p.ExitCode -ne 0) { throw ('Copy failed: ' + $p.Id) }
    }
    $restartCopy = Start-Copy 'restart' 'host' $true
    Wait-Signal 'restart-done' 150
    if (-not $restartCopy.WaitForExit(30000) -or $restartCopy.ExitCode -ne 0) { throw 'Restart check failed.' }
    $checks = @(Get-ChildItem -LiteralPath $run -Filter '*-checks.txt' | Get-Content)
    $failures = @($checks | Where-Object {$_ -match '^FAIL '})
    Write-Output ('Run: ' + $run)
    Write-Output ('Checks: ' + $checks.Count + '; failures: ' + $failures.Count)
    if ($failures.Count) { $failures; exit 1 }
} finally {
    foreach ($p in $owned) { if (-not $p.HasExited) { Stop-Process -Id $p.Id -ErrorAction SilentlyContinue } }
}
