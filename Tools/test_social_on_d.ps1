param(
    [int]$Port = 7797,
    [int]$Width = 960, [int]$Height = 540,
    [string]$Exe = '',
    # through Unity Relay with a session code instead of LAN over 127.0.0.1
    [switch]$Relay,
    # only check this computer's real microphone through the Voice chat window (one copy, no session, ~25 s)
    [switch]$Mic
)
# Chat and proximity voice with three copies of the built game on this machine (SidSocialTest): host, visitor and third,
# each with its own save folder and a generated test voice instead of the microphone (-sidneyVoiceTone).  Halfway through,
# the third player's game is killed (a dropped connection) and started again with the same save, so it rejoins as the
# same player.  Everything stays on D: (LocalToolData/Social/test/<time>); the summary is report.md there.
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
if (-not $Exe) { $Exe = Join-Path $root 'Builds/Windows/SidneyHarbor.exe' }
if (-not (Test-Path -LiteralPath $Exe)) { throw "Build the player first: $Exe" }
$out = Join-Path $root ('LocalToolData/Social/test/' + $(if ($Relay) { 'relay-' } else { '' }) + (Get-Date -Format 'yyyyMMdd-HHmmss'))
New-Item -ItemType Directory -Force -Path $out | Out-Null
$env:TEMP = $env:TMP = Join-Path $root 'LocalToolData/Temp'

function Start-Copy([string]$role, [string]$name, [string[]]$extra, [switch]$KeepSave) {
    $save = Join-Path $out ('save-' + $name)
    New-Item -ItemType Directory -Force -Path $save | Out-Null
    # light settings so three copies fit on one machine; a restarted copy keeps its own (and with it its player id)
    if (-not $KeepSave) { Set-Content -LiteralPath (Join-Path $save 'sidney_settings.json') -Value ('{"quality":0,"fps":30,"playerName":"' + $name + '"}') -Encoding ascii }
    $argList = @('-screen-width', $Width, '-screen-height', $Height, '-screen-fullscreen', '0', '-force-d3d11',
        '-logFile', ('"' + (Join-Path $out ($role + '-player.log')) + '"'),
        '-sidneySaveDir', ('"' + $save + '"'), '-sidneyOnlineName', $name,
        '-sidneySocialTest', $role, '-sidneySocialTestOut', ('"' + $out + '"')) + $extra
    if ($role -ne 'mic') { $argList += '-sidneyVoiceTone' }      # a generated voice instead of the microphone
    $p = Start-Process -FilePath $Exe -ArgumentList $argList -PassThru
    Write-Host ("{0} started (pid {1})" -f $role, $p.Id)
    return $p
}

$procs = @{}
if ($Mic) {
    $p = Start-Copy 'mic' 'mic' @()
    $p.WaitForExit(120000) | Out-Null
    if (-not $p.HasExited) { Stop-Process -Id $p.Id -Force }
    $f = Join-Path $out 'mic-checks.txt'
    if (-not (Test-Path $f)) { Write-Output "no checks file (see $out)"; exit 2 }
    Get-Content $f | Where-Object { $_ -like 'PASS *' -or $_ -like 'FAIL *' }
    Write-Output "results: $out"
    if (Select-String -LiteralPath $f -Pattern '^FAIL' -Quiet) { exit 1 }
    exit 0
}
if ($Relay) {
    $procs.host = Start-Copy 'host' 'host' @('-sidneyOnlineHost')
    $log = Join-Path $out 'host-player.log'; $wait = (Get-Date).AddSeconds(120); $code = $null
    while (-not $code -and (Get-Date) -lt $wait -and -not $procs.host.HasExited) {
        Start-Sleep -Seconds 1
        if (Test-Path $log) { $m = Select-String -LiteralPath $log -Pattern 'SidOnline: session \S+ code (\w+)' | Select-Object -Last 1; if ($m) { $code = $m.Matches[0].Groups[1].Value } }
    }
    if (-not $code) { Write-Output 'the host never opened a Relay session (see host-player.log)'; if (-not $procs.host.HasExited) { Stop-Process -Id $procs.host.Id -Force }; exit 6 }
    Write-Output "session code: $code"
    $join = @('-sidneyOnlineJoin', $code)
} else {
    $procs.host = Start-Copy 'host' 'host' @('-sidneyOnlineHostLan', $Port, '-sidneyOnlineListen', '127.0.0.1')
    Start-Sleep -Seconds 20
    $join = @('-sidneyOnlineJoinLan', ('127.0.0.1:' + $Port))
}
$procs.visitor = Start-Copy 'visitor' 'visitor' $join
Start-Sleep -Seconds 6
$procs.third = Start-Copy 'third' 'third' $join

# the host writes phase9.txt when it is time to drop the third player
$marker = Join-Path $out 'phase9.txt'; $wait = (Get-Date).AddMinutes(6)
while (-not (Test-Path $marker) -and (Get-Date) -lt $wait -and -not $procs.host.HasExited) { Start-Sleep -Seconds 1 }
if (Test-Path $marker) {
    Start-Sleep -Seconds 2
    Write-Output 'killing the third copy (dropped connection), then starting it again'
    if (-not $procs.third.HasExited) { Stop-Process -Id $procs.third.Id -Force }
    Start-Sleep -Seconds 14
    $procs.third2 = Start-Copy 'third2' 'third' $join -KeepSave
} else { Write-Output 'the host never reached the reconnect step' }

$deadline = (Get-Date).AddMinutes(6)
while ((Get-Date) -lt $deadline -and ($procs.Values | Where-Object { -not $_.HasExited })) { Start-Sleep -Seconds 2 }
foreach ($p in $procs.Values) { if (-not $p.HasExited) { Write-Output ("still running, stopping pid {0}" -f $p.Id); Stop-Process -Id $p.Id -Force } }

# summary
$report = @('# Social test (' + $(if ($Relay) { 'Relay' } else { 'LAN 127.0.0.1' }) + ') ' + (Get-Date -Format 'yyyy-MM-dd HH:mm'), '')
$pass = 0; $fail = 0
foreach ($role in 'host', 'visitor', 'third', 'third2') {
    $f = Join-Path $out ($role + '-checks.txt')
    $note = if ($role -eq 'third') { 'Killed on purpose halfway: its checks up to then.' } else { '' }
    if (-not (Test-Path $f)) { $report += "## $role", '', '**FAIL** no checks file (the copy did not finish)', ''; $fail++; continue }
    $lines = Get-Content -LiteralPath $f
    $p = @($lines | Where-Object { $_ -like 'PASS *' }).Count; $x = @($lines | Where-Object { $_ -like 'FAIL *' }).Count
    $pass += $p; $fail += $x
    $report += "## $role ($p passed, $x failed)", ''
    if ($note) { $report += $note, '' }
    $report += ($lines | Where-Object { $_ -like 'PASS *' -or $_ -like 'FAIL *' } | ForEach-Object { '- ' + $_ })
    $voice = $lines | Where-Object { $_ -like 'Voice:*' }
    if ($voice) { $report += '', ('_' + $voice + '_') }
    $report += ''
}
$report = @($report[0], '', "**$pass passed, $fail failed**", '') + $report[2..($report.Count - 1)]
Set-Content -LiteralPath (Join-Path $out 'report.md') -Value $report -Encoding utf8
Write-Output "results: $out"
Write-Output "$pass passed, $fail failed"
if ($fail -gt 0) { exit 1 }
