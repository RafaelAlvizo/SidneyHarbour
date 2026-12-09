param(
    # players in the big private town: one more than the old 3-player limit by default (the town itself holds
    # SidOnline.PrivateCapacity = 8; this PC can't run 8 copies at once)
    [ValidateRange(2, 8)] [int]$Town = 4,
    [int]$Width = 800, [int]$Height = 450,
    [string]$Exe = '',
    # Drive the actual Multiplayer window to create and join towns, including by the displayed public row.
    [switch]$Lobby,
    # Send and accept a real friend invitation using two temporary accounts and a private Relay town.
    [switch]$Invites,
    [string]$FirebaseConfig = ''
)
# Public and private towns through Unity Relay (needs the Unity Cloud project link), several copies of the built game on
# this machine, each with its own save folder and the SidOnlineTest routines in SidOnlineTestServers.cs. At most $Town
# copies run at once. Every public town these copies open is in its own matchmaking pool, so they only find each other.
#   1. full + bad code: a private town of 2 (-sidneyOnlineCapacity 2) fills up; a probe on the title screen tries a code
#      no town uses (must be "bad code"), then the full town's code (must be "full").
#   2. big private town: a private town (default size 8) and $Town-1 visitors who join with its code; all see each other.
#   3. public: the private host stays; a player chooses Play public and must open a new public town (not land in the
#      private one), then a second player chooses Play public and must join that public town without a code.
# Results: LocalToolData/Online/test/servers-<time>/<role>-checks.txt (+ screenshots, logs) and summary.txt.
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
if (-not $Exe) { $Exe = Join-Path $root 'Builds/Windows/SidneyHarbor.exe' }
if (-not (Test-Path -LiteralPath $Exe)) { throw "Build the player first: $Exe" }
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$out = Join-Path $root ('LocalToolData/Online/test/servers-' + $stamp)
New-Item -ItemType Directory -Force -Path $out | Out-Null
$env:TEMP = $env:TMP = Join-Path $root 'LocalToolData/Temp'
$pool = 'srvtest-' + $stamp

function Start-Copy([string]$role, [string[]]$extra) {
    $save = Join-Path $out ('save-' + $role)
    New-Item -ItemType Directory -Force -Path $save | Out-Null
    Set-Content -LiteralPath (Join-Path $save 'sidney_settings.json') -Value ('{"quality":0,"fps":30,"playerName":"' + $role + '"}') -Encoding ascii
    $argList = @('-screen-width', $Width, '-screen-height', $Height, '-screen-fullscreen', '0', '-force-d3d11',
        '-logFile', ('"' + (Join-Path $out ($role + '-player.log')) + '"'),
        '-sidneySaveDir', ('"' + $save + '"'), '-sidneyOnlineName', $role, '-sidneyOnlinePool', $pool,
        '-sidneyOnlineTest', $role, '-sidneyOnlineTestOut', ('"' + $out + '"')) + $extra
    if ($FirebaseConfig) { $argList += @('-sidneyFirebaseConfig', ('"' + (Resolve-Path -LiteralPath $FirebaseConfig).Path + '"')) }
    $p = Start-Process -FilePath $Exe -ArgumentList $argList -WindowStyle Hidden -PassThru
    Write-Host ("{0} started (pid {1})" -f $role, $p.Id)
    return $p
}
function Wait-File([string]$name, [int]$seconds, $procs) {
    $f = Join-Path $out $name; $until = (Get-Date).AddSeconds($seconds)
    while (-not (Test-Path $f) -and (Get-Date) -lt $until) {
        if ($procs | Where-Object { $_.HasExited }) { break }
        Start-Sleep -Seconds 1
    }
    if (Test-Path $f) { return (Get-Content $f -Raw).Trim() }
    Write-Host "timed out waiting for $name"         # Write-Output would become the return value
    return $null
}
function Mark([string]$name, [string]$text = '') { Set-Content -LiteralPath (Join-Path $out $name) -Value $text -Encoding ascii }
function Wait-Exit($procs, [int]$seconds) {
    $until = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $until -and ($procs | Where-Object { -not $_.HasExited })) { Start-Sleep -Seconds 1 }
    foreach ($p in $procs) { if (-not $p.HasExited) { Write-Output ("still running, stopping pid {0}" -f $p.Id); Stop-Process -Id $p.Id -Force } }
}
$all = @()

if ($Invites) {
    $visit = @('-sidneyRequireAccount', '-sidneyOnlineTestScript', 'friendvisit')
    $all += Start-Copy 'host' $visit
    $all += Start-Copy 'guest' $visit
    Wait-Exit $all 600
    foreach ($role in 'host', 'guest') {
        $checks = Join-Path $out ($role + '-checks.txt')
        if (-not (Test-Path -LiteralPath $checks)) { throw "Missing $role result in $out" }
        Get-Content -LiteralPath $checks
        if (-not (Select-String -LiteralPath $checks -Pattern '^RESULT PASS$' -Quiet)) { throw "Friend visit failed in $out" }
    }
    Write-Output "results: $out"
    exit 0
}

# ---- 1. a full private town and a bad code
Write-Output '== 1. full town and bad code'
$hold = @('-sidneyOnlineTestScript', 'srvhold', '-sidneyOnlineTestTown', 'private')
$fhost = Start-Copy 'fhost' (@('-sidneyOnlineHost', '-sidneyOnlineCapacity', '2', '-sidneyOnlineTestExpect', '2', '-sidneyOnlineTestCap', '2') + $hold)
$all += $fhost
$fcode = Wait-File 'fhost-code.txt' 150 @($fhost)
if ($fcode) {
    Write-Output "full-town code: $fcode"
    $fguest = Start-Copy 'fguest' (@('-sidneyOnlineJoin', $fcode, '-sidneyOnlineTestExpect', '2', '-sidneyOnlineTestCap', '2') + $hold)
    $all += $fguest
    $hostReady = Wait-File 'fhost-ready.txt' 180 @($fhost, $fguest)
    $guestReady = Wait-File 'fguest-ready.txt' 60 @($fhost, $fguest)
    if ($hostReady -eq $fcode -and $guestReady -eq $fcode) {
        Mark 'full-code.txt' $fcode
        $probe = Start-Copy 'probe' @('-sidneyOnlineTestScript', 'srvprobe')
        $all += $probe
        Wait-Exit @($probe) 240
    }
    Mark 'fguest-leave.txt'; Wait-Exit @($fguest) 60
    Mark 'fhost-leave.txt'; Wait-Exit @($fhost) 60
} else { Wait-Exit @($fhost) 5 }

# ---- 2. a big private town, joined with its code
Write-Output "== 2. private town of $Town players"
$privateStart = if ($Lobby) { '-sidneyOnlineTestLobby', 'private' } else { '-sidneyOnlineHost' }
$phost = Start-Copy 'phost' (@($privateStart) + @('-sidneyOnlineTestExpect', $Town, '-sidneyOnlineTestCap', '8') + $hold)
$all += $phost
$pcode = Wait-File 'phost-code.txt' 150 @($phost)
$guests = @()
if ($pcode) {
    Write-Output "private town code: $pcode"
    for ($i = 1; $i -lt $Town; $i++) {
        $join = if ($Lobby) { '-sidneyOnlineTestLobby', 'code', '-sidneyOnlineTestCode', $pcode } else { '-sidneyOnlineJoin', $pcode }
        $guests += Start-Copy ('pg' + $i) (@($join) + @('-sidneyOnlineTestExpect', $Town, '-sidneyOnlineTestCap', '8') + $hold)
        Start-Sleep -Seconds 6           # session joins are rate limited per player, but spread them anyway
    }
    $all += $guests
    foreach ($r in @('phost') + (1..($Town - 1) | ForEach-Object { 'pg' + $_ })) { $null = Wait-File ($r + '-ready.txt') 200 (@($phost) + $guests) }
    # the visitors go home; the private host stays open for the public test
    for ($i = 1; $i -lt $Town; $i++) { Mark ('pg' + $i + '-leave.txt') }
    Wait-Exit $guests 90
}

# ---- 3. public play while the private town is open
Write-Output '== 3. public towns'
if ($pcode -and -not $phost.HasExited) {
    $open = if ($Lobby) { '-sidneyOnlineTestLobby', 'public' } else { '-sidneyOnlinePublic' }
    $opener = Start-Copy 'opener' (@($open) + @('-sidneyOnlineTestScript', 'srvopen', '-sidneyOnlineTestExpect', '2', '-sidneyOnlineTestTown', 'public', '-sidneyOnlineTestCap', '8'))
    $all += $opener
    $ocode = Wait-File 'opener-code.txt' 150 @($opener)
    if ($ocode) {
        Write-Output "public town code (never typed by anyone): $ocode"
        Start-Sleep -Seconds 4           # let the session search index the new town
        $browse = if ($Lobby) { '-sidneyOnlineTestLobby', 'listed' } else { '-sidneyOnlinePublic' }
        $pub = Start-Copy 'pub' (@($browse) + @('-sidneyOnlineTestScript', 'srvpublic', '-sidneyOnlineTestExpect', '2', '-sidneyOnlineTestTown', 'public', '-sidneyOnlineTestCap', '8'))
        $all += $pub
        $null = Wait-File 'pub-ready.txt' 200 @($opener, $pub)
        $null = Wait-File 'opener-ready.txt' 30 @($opener, $pub)
    }
}
Mark 'end.txt'
Wait-Exit $all 120

# ---- summary
$lines = @()
$fails = 0
foreach ($f in Get-ChildItem -LiteralPath $out -Filter '*-checks.txt' | Sort-Object LastWriteTime) {
    $role = $f.Name -replace '-checks.txt$', ''
    $c = Get-Content -LiteralPath $f.FullName
    $result = ($c | Select-Object -Last 1)
    if ($result -ne 'RESULT PASS') { $fails++ }
    $lines += "## $role : $result"
    $lines += $c | Select-Object -SkipLast 1 | ForEach-Object { '  ' + $_ }
}
$expected = @('fhost', 'fguest', 'probe', 'phost', 'opener', 'pub') + (1..($Town - 1) | ForEach-Object { 'pg' + $_ })
foreach ($r in $expected) { if (-not (Test-Path (Join-Path $out ($r + '-checks.txt')))) { $fails++; $lines += "## $r : NO RESULT (see $r-player.log)" } }
$lines += ''
$lines += $(if ($fails -eq 0) { 'OVERALL PASS' } else { "OVERALL FAIL ($fails copies)" })
Set-Content -LiteralPath (Join-Path $out 'summary.txt') -Value $lines -Encoding utf8
$lines | ForEach-Object { Write-Output $_ }
Write-Output "results: $out"
if ($fails -ne 0) { exit 1 }
