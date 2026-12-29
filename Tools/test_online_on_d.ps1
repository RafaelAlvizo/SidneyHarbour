param(
    # basic: host + 1 visitor who leaves on purpose.
    # three: host + visitor + a late joiner whose game is killed (dropped connection), then the host leaves.
    # cars: the visitor rides in the host's personal car, gets out, and drives a public town car.
    # cars3: cars, plus a third player without a car riding in the back.
    # sleep: the visitor goes to bed and gets up, the host goes to bed, the visitor too: one morning for both.
    # sleep3: the host goes to bed, then the visitor (two of three) while a third player stays up: morning for all three.
    # night: the town clock runs on through the host's pause menu; the host goes to bed while the visitor's pause menu is
    #        open (morning); both stay up past 2 am and dawn, the visitor in a window; leaving restores its own day.
    # homes: the host chooses its first lot; the visitor (a copy of that save, so its saved lot is taken) gets another
    #        lot for the visit, leaves and is home again; a neighbour's house fills the lot it left.
    # homes2: homes with House 2, the two-lot house: the host builds it on a pair of free lots, the visitor brings the
    #        same house and gets another pair; each sees the other's second lot taken, and the host refuses it to the visitor.
    # homes3: the same with House 3 (Bevan Avenue 288's design, also a two-lot house).
    # npchomes: the NPC placeholder houses with three players: the host builds on a lot that showed an NPC house, the visitor
    #        (a copy of its save) and a third player (a new life) do too; every screen shows each free lot's NPC design, never
    #        one on a player's lot, and each lot gets its NPC house back as its player leaves.
    # carlights: at night the host drives its car: the visitor sees its headlights, brake lamps, L off / on and the car go dark
    #        when the host gets out; then the visitor drives its own car with its lights on and the host sees them.
    # photo: the host takes photos in photo mode (and dances for one) while the visitor walks round it, then the visitor
    #        takes photos while the host walks: each side keeps seeing the other move, the session and clock carry on.
    # fishing: host and visitor fish side by side at the pier (SH-070), each in their own session: each sees the other's rod,
    #        catches and coins stay with whoever caught them, and the host finishing early leaves the visitor fishing.
    # overview: the camera view update (point and click, as players play): the host opens Town Overview and pans, turns and
    #        zooms over the town while the visitor walks round it, then the other way round: each side's character stands
    #        perfectly still (here and as the others see it), the session and clock carry on, Follow brings the camera back.
    # garden: the host builds a private house and plants lettuce in its garden; the visitor sees the host's yard garden but
    #        not its full garden, is refused from the street and at the closed door; the host opens the house (decorate and
    #        chores); the visitor walks in through the garden door, sees the same lettuce, plants tulips, waters, is refused
    #        picking and expanding, places a bench; the host sees all of it in its own garden; a host night grows it for both.
    # carcall: the host calls its own car (Actions, Call car) to where it stands: the visitor sees it drive, arrive and park, as one car.
    # carbump: three players with a car each; the host drives into the visitor (knocked over, seen by all), then creeps
    #        into them (shoved along); the third watches, then leaves and its car goes with it.
    # restaurant: host and visitor in the Restaurant & Bar together: the host at the bar sees the visitor come in, dance
    #        and sit at a table (that chair is busy for the host); the host's stool is busy for the visitor; both go out.
    # cafe: host and visitor in Morning Tide Coffee House together: the host on the sofa sees the visitor come in and sit
    #        at a table (that armchair is busy for the host); the host's place on the sofa is busy for the visitor; both go out.
    # theater: host and visitor watch the film that comes with the build in the Star Theater, the visitor's own clock 7 s wrong:
    #        both must see the same moment (the host's shared show clock); each one's seat is busy for the other; both go out.
    # library: host and visitor in the Sidney Library together: the host in an armchair sees the visitor come in and sit
    #        (that armchair is busy for the host); the host's armchair is busy for the visitor; both go out.
    # arcade: host and visitor at the Harbor Arcade on Beacon Avenue: both find its door on Beacon Avenue, the host plays at a
    #        machine and sees the visitor come in and play at another (that machine is busy for the host); the host's
    #        machine is busy for the visitor; both go back out to the arcade's door on Beacon Avenue.
    # beacon: host and visitor in a town whose shops stand on Beacon Avenue only (Nov 2026): each checks every store opens onto
    #        Beacon Avenue and the 64 neighbour homes stand where the data puts them; both walk up the front path of the home on
    #        the arcade's former lot (each sees the other there, the house's wall stops the visitor), then meet at the arcade's door.
    # bank: host and visitor in the Sidney Harbour Bank together: the host in an armchair sees the visitor come in and sit
    #        (that armchair is busy for the host); the host's armchair is busy for the visitor; both go out.
    # grace: host and visitor visit Grace's House together (ticket 14J): the host on the sofa sees the visitor come in by the terrace, go upstairs and down, and sit
    # stitchery: host and visitor in The Stitchery together: the host on a workshop chair sees the visitor come in and sit
    #        (that chair is busy for the host); the host's chair is busy for the visitor; both go out.
    # boats: four players (host, visitor, third, fourth) each unlock boat driving, moor their own boat at the wharf, climb in
    #        together and drive at once: every screen shows the other three boats at their own berths with their captains at the
    #        helm, gliding where they drive, never on land; everyone climbs out and is back on foot.
    # nightsolo: one offline player stays outside through midnight, 2 am and dawn, then plays and sleeps voluntarily.
    # mystery: host + visitor play a whole Mystery Club case as a team of two (roles at random, a shared dispatch grid, a
    #        wrong answer and a wrong check turned down, the compass back to Maria, the coins and the badge once).
    # mystery3: three players; the third leaves once the case is open, the host takes over its lead and the two finish it.
    # mysteryrejoin: the visitor's game is killed mid-case; the host keeps its place; it comes back with the same save and
    #        settings (the same player id) and the team finishes the case.
    [ValidateSet('basic','three','cars','cars3','sleep','sleep3','night','nightsolo','homes','homes2','homes3','npchomes','carbump','carcall','carlights','photo','fishing','overview','garden','restaurant','cafe','theater','library','arcade','beacon','bank','stitchery','grace','boats','mystery','mystery3','mysteryrejoin')] [string]$Scenario = 'basic',
    [int]$Port = 7787,
    # boats: how many copies play (3 or 4; four copies need a strong machine)
    [int]$BoatPlayers = 3,
    [int]$Width = 960, [int]$Height = 540,
    [string]$Exe = '',
    [string]$MailboxPlots = '',
    [string]$ElevationPlots = '',
    # through Unity Relay with a session code (needs the Unity Cloud project link) instead of LAN over 127.0.0.1
    [switch]$Relay,
    # LAN, but the host listens on every network card and the visitors find its town the way the lobby does
    # (SidLanBeacon announcements, -sidneyOnlineFindLan) instead of being given 127.0.0.1
    [switch]$Discover
)
# Runs several copies of the built game on this machine (LAN mode over 127.0.0.1, or -Relay), each with its own save folder,
# log and the SidOnlineTest routine, then summarises them with Tools/online_test_report.py.
# Everything stays on D: (LocalToolData/Online/test/<scenario>-<time>).
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
if (-not $Exe) { $Exe = Join-Path $root 'Builds/Windows/SidneyHarbor.exe' }
if (-not (Test-Path -LiteralPath $Exe)) { throw "Build the player first: $Exe" }
$out = Join-Path $root ('LocalToolData/Online/test/' + $Scenario + $(if ($Relay) { '-relay' } elseif ($Discover) { '-discover' } else { '' }) + '-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
New-Item -ItemType Directory -Force -Path $out | Out-Null
$env:TEMP = $env:TMP = Join-Path $root 'LocalToolData/Temp'

function Start-Copy([string]$role, [string[]]$extra, [switch]$KeepSettings) {
    $save = Join-Path $out ('save-' + $role)
    New-Item -ItemType Directory -Force -Path $save | Out-Null
    # light settings so several copies fit on one machine (the save folder is this copy's own); a copy started again
    # (-KeepSettings) keeps its settings, and with them its player id
    if (-not $KeepSettings) { Set-Content -LiteralPath (Join-Path $save 'sidney_settings.json') -Value ('{"quality":0,"fps":30,"playerName":"' + $role + '"}') -Encoding ascii }
    $argList = @('-screen-width', $Width, '-screen-height', $Height, '-screen-fullscreen', '0', '-force-d3d11',
        '-logFile', ('"' + (Join-Path $out ($role + '-player.log')) + '"'),
        '-sidneySaveDir', ('"' + $save + '"'), '-sidneyOnlineName', $role,
        '-sidneyOnlineTest', $role, '-sidneyOnlineTestOut', ('"' + $out + '"')) + $extra
    if ($Scenario -eq 'boats') { $argList += @('-sidneyOnlineTestPlayers', $BoatPlayers) }
    if ($Scenario -eq 'mysteryrejoin' -and $role -eq 'host') { $argList += @('-sidneyOnlineTestRejoin', '1') }     # the host checks the dropped player's place is kept
    if ($MailboxPlots) { $argList += @('-sidneyMailboxPlots', $MailboxPlots) }
    if ($ElevationPlots) { $argList += @('-sidneyHouseElevationPlots', $ElevationPlots) }
    if ($Scenario -eq 'homes2') { $argList += @('-sidneyOnlineTwoLot') }      # House 2: both players' houses take two lots
    if ($Scenario -eq 'homes3') { $argList += @('-sidneyOnlineTwoLot', '-sidneyOnlineTwoLotType', 'house3') }      # House 3: the same
    if ($Scenario -eq 'theater') { $argList += @('-sidneyTheaterFile', ('"' + (Join-Path $root 'Assets/Sidney/Resources/StarTheater/programme.json') + '"')) }      # the film that comes with the build, whatever is on
    if ($Scenario -eq 'overview') { $argList += @('-sidneyClickMove') }      # the camera views as players have them (point and click)
    $p = Start-Process -FilePath $Exe -ArgumentList $argList -WindowStyle Hidden -PassThru
    Write-Host ("{0} started (pid {1})" -f $role, $p.Id)      # Write-Output would become part of the return value
    return $p
}

if ($Scenario -eq 'nightsolo') {
    $solo = Start-Copy 'solo' @('-sidneyAutoplay', '-sidneyOnlineTestScript', 'nightsolo')
    $deadline = (Get-Date).AddMinutes(3)
    while (-not $solo.HasExited -and (Get-Date) -lt $deadline) { Start-Sleep -Seconds 2 }
    if (-not $solo.HasExited) { Stop-Process -Id $solo.Id -Force; throw "Solo nighttime audit timed out: $out" }
    $checks = Join-Path $out 'solo-checks.txt'
    if (-not (Test-Path -LiteralPath $checks)) { throw "Solo nighttime audit produced no checks: $out" }
    Get-Content -LiteralPath $checks
    if (-not (Select-String -LiteralPath $checks -Pattern '^RESULT PASS$' -Quiet)) { throw "Solo nighttime audit failed: $out" }
    Write-Output "results: $out"
    exit 0
}

$procs = @{}
$hostScript = if ($Scenario -like 'cars*') { 'carhost' } elseif ($Scenario -eq 'carbump') { 'bumphost' } elseif ($Scenario -eq 'carcall') { 'callhost' } elseif ($Scenario -eq 'carlights') { 'lighthost' } elseif ($Scenario -eq 'photo') { 'photohost' } elseif ($Scenario -eq 'fishing') { 'fishhost' } elseif ($Scenario -eq 'overview') { 'overviewhost' } elseif ($Scenario -eq 'garden') { 'gardenhost' } elseif ($Scenario -like 'sleep*') { 'sleephost' } elseif ($Scenario -eq 'night') { 'nighthost' } elseif ($Scenario -like 'homes*') { 'homehost' } elseif ($Scenario -eq 'npchomes') { 'npchost' } elseif ($Scenario -eq 'restaurant') { 'restohost' } elseif ($Scenario -eq 'cafe') { 'cafehost' } elseif ($Scenario -eq 'theater') { 'theaterhost' } elseif ($Scenario -eq 'library') { 'libhost' } elseif ($Scenario -eq 'arcade') { 'arcadehost' } elseif ($Scenario -eq 'beacon') { 'beaconhost' } elseif ($Scenario -eq 'bank') { 'bankhost' } elseif ($Scenario -eq 'stitchery') { 'stitchhost' } elseif ($Scenario -eq 'grace') { 'gracehost' } elseif ($Scenario -eq 'boats') { 'boats' } elseif ($Scenario -like 'mystery*') { 'mysteryhost' } else { 'host' }
$guests = if ($Scenario -eq 'cars3' -or $Scenario -eq 'sleep3' -or $Scenario -eq 'carbump' -or $Scenario -eq 'npchomes' -or $Scenario -eq 'mystery3') { '2' } elseif ($Scenario -eq 'boats') { [string]($BoatPlayers - 1) } else { '1' }
if ($Relay) {
    # the host's session code only exists once its session is up: SidOnlineTest writes it to host-code.txt
    $procs.host = Start-Copy 'host' @('-sidneyOnlineHost', '-sidneyOnlineTestScript', $hostScript, '-sidneyOnlineTestGuests', $guests)
    $codeFile = Join-Path $out 'host-code.txt'; $wait = (Get-Date).AddSeconds(120)
    while (-not (Test-Path $codeFile) -and (Get-Date) -lt $wait -and -not $procs.host.HasExited) { Start-Sleep -Seconds 1 }
    if (-not (Test-Path $codeFile)) { Write-Output 'the host never opened a Relay session (see host-player.log)'; if (-not $procs.host.HasExited) { Stop-Process -Id $procs.host.Id -Force }; exit 6 }
    $code = (Get-Content $codeFile -Raw).Trim()
    Write-Output "session code: $code"
    $join = @('-sidneyOnlineJoin', $code)
} elseif ($Discover) {
    $procs.host = Start-Copy 'host' @('-sidneyOnlineHostLan', $Port, '-sidneyOnlineTestScript', $hostScript, '-sidneyOnlineTestGuests', $guests)
    Start-Sleep -Seconds 20
    $join = @('-sidneyOnlineFindLan')
} else {
    $procs.host = Start-Copy 'host' @('-sidneyOnlineHostLan', $Port, '-sidneyOnlineListen', '127.0.0.1', '-sidneyOnlineTestScript', $hostScript, '-sidneyOnlineTestGuests', $guests)
    Start-Sleep -Seconds 20
    $join = @('-sidneyOnlineJoinLan', ('127.0.0.1:' + $Port))
}
if ($Scenario -like 'cars*') {
    $procs.visitor = Start-Copy 'visitor' ($join + @('-sidneyOnlineTestScript', 'carguest'))
    if ($Scenario -eq 'cars3') { Start-Sleep -Seconds 6; $procs.third = Start-Copy 'third' ($join + @('-sidneyOnlineTestScript', 'carthird')) }
} elseif ($Scenario -eq 'carlights') {
    $procs.visitor = Start-Copy 'visitor' ($join + @('-sidneyOnlineTestScript', 'lightguest'))
} elseif ($Scenario -eq 'photo') {
    $procs.visitor = Start-Copy 'visitor' ($join + @('-sidneyOnlineTestScript', 'photoguest'))
} elseif ($Scenario -eq 'fishing') {
    $procs.visitor = Start-Copy 'visitor' ($join + @('-sidneyOnlineTestScript', 'fishguest'))
} elseif ($Scenario -eq 'overview') {
    $procs.visitor = Start-Copy 'visitor' ($join + @('-sidneyOnlineTestScript', 'overviewguest'))
} elseif ($Scenario -eq 'garden') {
    $procs.visitor = Start-Copy 'visitor' ($join + @('-sidneyOnlineTestScript', 'gardenguest'))
} elseif ($Scenario -eq 'carcall') {
    $procs.visitor = Start-Copy 'visitor' ($join + @('-sidneyOnlineTestScript', 'callguest'))
} elseif ($Scenario -eq 'carbump') {
    $procs.visitor = Start-Copy 'visitor' ($join + @('-sidneyOnlineTestScript', 'bumpguest'))
    Start-Sleep -Seconds 6
    $procs.third = Start-Copy 'third' ($join + @('-sidneyOnlineTestScript', 'bumpthird'))
} elseif ($Scenario -eq 'sleep') {
    $procs.visitor = Start-Copy 'visitor' ($join + @('-sidneyOnlineTestScript', 'sleepguest'))
} elseif ($Scenario -eq 'night') {
    $procs.visitor = Start-Copy 'visitor' ($join + @('-sidneyOnlineTestScript', 'nightguest'))
} elseif ($Scenario -eq 'sleep3') {
    $procs.visitor = Start-Copy 'visitor' ($join + @('-sidneyOnlineTestScript', 'sleepstay'))
    Start-Sleep -Seconds 6
    $procs.third = Start-Copy 'third' ($join + @('-sidneyOnlineTestScript', 'sleepthird'))
} elseif ($Scenario -like 'homes*' -or $Scenario -eq 'npchomes') {
    # the visitor starts from the host's save once the host has built its first home (host-built.txt)
    $built = Join-Path $out 'host-built.txt'; $wait = (Get-Date).AddSeconds(120)
    while (-not (Test-Path $built) -and (Get-Date) -lt $wait -and -not $procs.host.HasExited) { Start-Sleep -Seconds 1 }
    if (-not (Test-Path $built)) { Write-Output 'the host never built its home (see host-player.log)' }
    $visitorSave = Join-Path $out 'save-visitor'
    New-Item -ItemType Directory -Force -Path $visitorSave | Out-Null
    Copy-Item -LiteralPath (Join-Path $out 'save-host/sidney_save.json') -Destination (Join-Path $visitorSave 'sidney_save.json')
    if ($Scenario -eq 'npchomes') {
        # the visitor stays until the third player's house stands too; the third starts from a new life
        $procs.visitor = Start-Copy 'visitor' ($join + @('-sidneyOnlineTestScript', 'homeguest', '-sidneyOnlineNpcStay'))
        Start-Sleep -Seconds 4
        $procs.third = Start-Copy 'third' ($join + @('-sidneyOnlineTestScript', 'npcthird'))
    } else {
        $procs.visitor = Start-Copy 'visitor' ($join + @('-sidneyOnlineTestScript', 'homeguest'))
    }
} elseif ($Scenario -eq 'restaurant') {
    $procs.visitor = Start-Copy 'visitor' ($join + @('-sidneyOnlineTestScript', 'restoguest'))
} elseif ($Scenario -eq 'theater') {
    $procs.visitor = Start-Copy 'visitor' ($join + @('-sidneyOnlineTestScript', 'theaterguest'))
} elseif ($Scenario -eq 'cafe') {
    $procs.visitor = Start-Copy 'visitor' ($join + @('-sidneyOnlineTestScript', 'cafeguest'))
} elseif ($Scenario -eq 'library') {
    $procs.visitor = Start-Copy 'visitor' ($join + @('-sidneyOnlineTestScript', 'libguest'))
} elseif ($Scenario -eq 'arcade') {
    $procs.visitor = Start-Copy 'visitor' ($join + @('-sidneyOnlineTestScript', 'arcadeguest'))
} elseif ($Scenario -eq 'beacon') {
    $procs.visitor = Start-Copy 'visitor' ($join + @('-sidneyOnlineTestScript', 'beaconguest'))
} elseif ($Scenario -eq 'bank') {
    $procs.visitor = Start-Copy 'visitor' ($join + @('-sidneyOnlineTestScript', 'bankguest'))
} elseif ($Scenario -eq 'boats') {
    $procs.visitor = Start-Copy 'visitor' ($join + @('-sidneyOnlineTestScript', 'boats'))
    Start-Sleep -Seconds 25
    $procs.third = Start-Copy 'third' ($join + @('-sidneyOnlineTestScript', 'boats'))
    if ($BoatPlayers -ge 4) { Start-Sleep -Seconds 25; $procs.fourth = Start-Copy 'fourth' ($join + @('-sidneyOnlineTestScript', 'boats')) }
} elseif ($Scenario -eq 'stitchery') {
    $procs.visitor = Start-Copy 'visitor' ($join + @('-sidneyOnlineTestScript', 'stitchguest'))
} elseif ($Scenario -eq 'grace') {
    $procs.visitor = Start-Copy 'visitor' ($join + @('-sidneyOnlineTestScript', 'graceguest'))
} elseif ($Scenario -eq 'mystery') {
    $procs.visitor = Start-Copy 'visitor' ($join + @('-sidneyOnlineTestScript', 'mysteryguest'))
} elseif ($Scenario -eq 'mystery3') {
    $procs.visitor = Start-Copy 'visitor' ($join + @('-sidneyOnlineTestScript', 'mysteryguest'))
    Start-Sleep -Seconds 6
    $procs.third = Start-Copy 'third' ($join + @('-sidneyOnlineTestScript', 'mysterythird'))
} elseif ($Scenario -eq 'mysteryrejoin') {
    # the visitor is killed once the case is open (it says so in visitor-mystery-drop.txt), then comes back with the same
    # save folder and settings (so the same player id), as a player whose connection dropped would
    $procs.visitor = Start-Copy 'visitor' ($join + @('-sidneyOnlineTestScript', 'mysteryguest', '-sidneyOnlineTestRejoin', '1'))
    $drop = Join-Path $out 'visitor-mystery-drop.txt'; $wait = (Get-Date).AddSeconds(240)
    while (-not (Test-Path $drop) -and (Get-Date) -lt $wait -and -not $procs.visitor.HasExited) { Start-Sleep -Seconds 1 }
    if (Test-Path $drop) {
        Write-Output 'killing the visitor mid-case (dropped connection)'
        Stop-Process -Id $procs.visitor.Id -Force
        Start-Sleep -Seconds 8
        Rename-Item -LiteralPath (Join-Path $out 'visitor-player.log') -NewName 'visitor-first-player.log' -ErrorAction SilentlyContinue
        foreach ($f in 'visitor-checks.txt', 'visitor-events.txt', 'visitor-samples.csv') { Rename-Item -LiteralPath (Join-Path $out $f) -NewName ('first-' + $f) -ErrorAction SilentlyContinue }
        $procs.visitor = Start-Copy 'visitor' ($join + @('-sidneyOnlineTestScript', 'mysteryback')) -KeepSettings
    } else { Write-Output 'the visitor never reached the case (see visitor-player.log)' }
} elseif ($Scenario -eq 'basic') {
    $procs.visitor = Start-Copy 'visitor' ($join + @('-sidneyOnlineTestQuitAt', '52'))
} else {
    $procs.visitor = Start-Copy 'visitor' ($join + @('-sidneyOnlineTestSeconds', '62'))
    Start-Sleep -Seconds 15
    $procs.late = Start-Copy 'late' $join
    Start-Sleep -Seconds 37
    Write-Output 'killing the late joiner (dropped connection test)'
    Stop-Process -Id $procs.late.Id -Force
}
# host quits on its own once the visitors are gone (or after its QuitAt); wait for everyone
$deadline = (Get-Date).AddMinutes($(if ($Scenario -eq 'boats') { 14 } elseif ($Scenario -like 'mystery*') { 8 } else { 4 }))
while ((Get-Date) -lt $deadline -and ($procs.Values | Where-Object { -not $_.HasExited })) { Start-Sleep -Seconds 2 }
foreach ($p in $procs.Values) { if (-not $p.HasExited) { Write-Output ("still running after 4 min, stopping pid {0}" -f $p.Id); Stop-Process -Id $p.Id -Force } }
Write-Output "results: $out"
& python (Join-Path $PSScriptRoot 'online_test_report.py') $out
