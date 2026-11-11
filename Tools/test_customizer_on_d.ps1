param(
    # solo: one player - the character selector, hair / skin / eye colours, a failed save, play, the closet, rejoining,
    #       old and damaged saves.
    # net:  three copies over LAN (127.0.0.1) - a host and a visitor change their characters and see each other's; a
    #       third joins afterwards and must see what they wear now.
    # all:  both.
    [ValidateSet('solo','net','all')] [string]$Scenario = 'all',
    [int]$Port = 7793,
    [int]$Width = 1600, [int]$Height = 900,
    [string]$Exe = ''
)
# Acceptance run for the character selector, its colour edits, the closet and appearance sync (SidCustomizerTest in the built game).
# Each copy has its own save folder; everything stays on D: (LocalToolData/Customizer/test/<time>).
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
if (-not $Exe) { $Exe = Join-Path $root 'Builds/Windows/SidneyHarbor.exe' }
if (-not (Test-Path -LiteralPath $Exe)) { throw "Build the player first: $Exe" }
$out = Join-Path $root ('LocalToolData/Customizer/test/' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
New-Item -ItemType Directory -Force -Path $out | Out-Null
$env:TEMP = $env:TMP = Join-Path $root 'LocalToolData/Temp'

function Start-Copy([string]$role, [int]$w, [int]$h, [string[]]$extra) {
    $save = Join-Path $out ('save-' + $role)
    New-Item -ItemType Directory -Force -Path $save | Out-Null
    Set-Content -LiteralPath (Join-Path $save 'sidney_settings.json') -Value ('{"quality":0,"fps":30,"playerName":"' + $role + '"}') -Encoding ascii
    $argList = @('-screen-width', $w, '-screen-height', $h, '-screen-fullscreen', '0', '-force-d3d11',
        '-logFile', ('"' + (Join-Path $out ($role + '-player.log')) + '"'),
        '-sidneySaveDir', ('"' + $save + '"'), '-sidneyCustomizerTest', ('"' + $out + '"')) + $extra
    $p = Start-Process -FilePath $Exe -ArgumentList $argList -WindowStyle Hidden -PassThru
    Write-Host ("{0} started (pid {1})" -f $role, $p.Id)
    return $p
}
function Wait-Copies($procs, [int]$minutes) {
    $deadline = (Get-Date).AddMinutes($minutes)
    while (($procs | Where-Object { -not $_.HasExited }) -and (Get-Date) -lt $deadline) { Start-Sleep -Seconds 2 }
    foreach ($p in $procs) { if (-not $p.HasExited) { Stop-Process -Id $p.Id -Force; Write-Host "pid $($p.Id) timed out and was stopped" } }
}

if ($Scenario -in 'solo','all') {
    $solo = Start-Copy 'solo' $Width $Height @('-sidneyRequireCharacter')
    Wait-Copies @($solo) 8
}
if ($Scenario -in 'net','all') {
    $hostP = Start-Copy 'host' 960 540 @('-sidneyOnlineName', 'host', '-sidneyOnlineHostLan', $Port, '-sidneyOnlineListen', '127.0.0.1', '-sidneyCustomizerNet', 'host')
    Start-Sleep -Seconds 20
    $join = @('-sidneyOnlineJoinLan', ('127.0.0.1:' + $Port))
    $visitor = Start-Copy 'visitor' 960 540 ($join + @('-sidneyOnlineName', 'visitor', '-sidneyCustomizerNet', 'visitor'))
    # the late joiner comes once the host wears its last look
    $final = Join-Path $out 'host-final.txt'; $wait = (Get-Date).AddMinutes(4)
    while (-not (Test-Path $final) -and (Get-Date) -lt $wait -and -not $hostP.HasExited) { Start-Sleep -Seconds 1 }
    Start-Sleep -Seconds 4
    $late = Start-Copy 'late' 960 540 ($join + @('-sidneyOnlineName', 'late', '-sidneyCustomizerNet', 'late'))
    Wait-Copies @($hostP, $visitor, $late) 7
}

$pass = 0; $fail = 0; $missing = @()
$roles = @(); if ($Scenario -in 'solo','all') { $roles += 'solo' }; if ($Scenario -in 'net','all') { $roles += 'host','visitor','late' }
foreach ($role in $roles) {
    $file = Join-Path $out ($role + '-checks.txt')
    if (-not (Test-Path $file)) { $missing += $role; continue }
    $lines = Get-Content -LiteralPath $file
    if (-not ($lines | Where-Object { $_ -like 'DONE*' })) { $missing += "$role (did not finish)" }
    $pass += @($lines | Where-Object { $_ -like 'PASS*' }).Count
    $bad = @($lines | Where-Object { $_ -like 'FAIL*' -or $_ -like 'ERROR*' }); $fail += $bad.Count
    Write-Output ("--- {0}: {1} pass, {2} fail" -f $role, @($lines | Where-Object { $_ -like 'PASS*' }).Count, $bad.Count)
    $bad | ForEach-Object { Write-Output ('    ' + $_) }
    $lines | Where-Object { $_ -like 'NOTE*' } | ForEach-Object { Write-Output ('    ' + $_) }
}
Write-Output ("RESULT {0} pass, {1} fail{2}; results in {3}" -f $pass, $fail, $(if ($missing) { ', missing: ' + ($missing -join ', ') } else { '' }), $out)
if ($fail -gt 0 -or $missing) { exit 1 }
