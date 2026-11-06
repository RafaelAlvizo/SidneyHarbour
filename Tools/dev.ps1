# Town Planner / developer mode launcher (dev.cmd). See Docs/TOWN_PLANNER.md.
# Runs the game itself (Builds\Windows\SidneyHarbor.exe) with the dev-mode options. No Unity editor window.
#   dev                 play the local build in dev mode (settled town)
#   dev new             same, with the lots vacant ("new life": homes hidden while choosing a lot)
#   dev load <name>     same, then load Reports\Sidney\TownPlanner\Proposals\<name>.townplan.json
#   dev build           rebuild the local game first (Unity runs hidden, the same build as Global.cmd), then play
#   dev test            run the automated planner check in the game, print the report, quit
#   dev houses          play in dev mode, opened on the Houses view (each house outside / inside, prices, export)
#   dev houses test     run the automated Houses check in the game, print the report, quit
# If the local build is older than the planner, dev rebuilds it once, hidden, before playing.
# The planner never edits Assets\, the scene or a normal save: it plays with its own save folder.
# (Only the Houses view's "Write to game data" button, pressed twice, sets house prices in sidney_plots.json.)
param(
    [Parameter(Position = 0)][string]$Mode = '',
    [Parameter(Position = 1)][string]$Name = ''
)
$ErrorActionPreference = 'Stop'
$ProjectRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
Set-Location -LiteralPath $ProjectRoot
try { $Host.UI.RawUI.WindowTitle = 'Sidney Harbour - dev mode' } catch { }

$Planner = Join-Path $ProjectRoot 'Reports\Sidney\TownPlanner'
$Exe = Join-Path $ProjectRoot 'Builds\Windows\SidneyHarbor.exe'
$Dll = Join-Path $ProjectRoot 'Builds\Windows\SidneyHarbor_Data\Managed\Assembly-CSharp.dll'
New-Item -ItemType Directory -Force -Path $Planner | Out-Null

function Show-Help {
    Write-Host ''
    Write-Host '  Sidney Harbour - dev mode (Town Planner)' -ForegroundColor Cyan
    Write-Host ''
    Write-Host '    dev              play the local game build in dev mode'
    Write-Host '    dev new          same, with the residential lots vacant (new-life state)'
    Write-Host '    dev load <name>  same, then load a saved proposal'
    Write-Host '    dev build        rebuild the local game first (hidden Unity, several minutes), then play'
    Write-Host '    dev test         automated check of the planner in the game (writes a report, then quits)'
    Write-Host '    dev houses       open dev mode on the Houses view: every house outside and inside, set prices or free,'
    Write-Host '                     export the prices alone for an AI chat (F6 in dev mode does the same)'
    Write-Host '    dev houses test  automated check of the Houses view (writes a report, then quits)'
    Write-Host ''
    Write-Host "  Proposals: $Planner\Proposals"
    Write-Host "  Exports:   $Planner\Exports  (JSON + Markdown for an AI assistant)"
    Write-Host "  Houses:    $Planner\Houses\house-prices.json  (house prices only, for an AI chat)"
    Write-Host '  In the game press F1 for the dev-mode controls. Guide: Docs\TOWN_PLANNER.md'
    Write-Host ''
}

function Test-BuildHasPlanner {
    if (-not (Test-Path -LiteralPath $Exe) -or -not (Test-Path -LiteralPath $Dll)) { return $false }
    return [System.Text.Encoding]::ASCII.GetString([System.IO.File]::ReadAllBytes($Dll)).Contains('SidPlannerHousesTest')
}

function Get-NewerScripts {
    # game scripts changed after the local build was made
    if (-not (Test-Path -LiteralPath $Dll)) { return @() }
    $built = (Get-Item -LiteralPath $Dll).LastWriteTimeUtc
    return @(Get-ChildItem -LiteralPath (Join-Path $ProjectRoot 'Assets') -Recurse -File -Include '*.cs', '*.shader' -ErrorAction SilentlyContinue |
        Where-Object { $_.LastWriteTimeUtc -gt $built.AddSeconds(5) -and $_.FullName -notmatch '\\Editor\\' })
}

function Invoke-Build {
    # the same hidden player build as Global.cmd (Manual, 4): no editor window, output Builds\Windows only
    Write-Host ''
    Write-Host '  Building the local game (Unity runs hidden; this takes several minutes)...' -ForegroundColor Cyan
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'global.ps1') -Action BuildLocal | Out-Host
    if ($LASTEXITCODE -ne 0) { Write-Host '  The build did not finish, so dev mode was not started.' -ForegroundColor Red; return $false }
    return $true
}

function Start-Game([string[]]$Flags, [switch]$Wait) {
    $logs = Join-Path $ProjectRoot 'LocalToolData\PlayerLogs'
    New-Item -ItemType Directory -Force -Path $logs | Out-Null
    $log = Join-Path $logs 'dev-mode.log'
    $gameArgs = @('-logFile', ('"' + $log + '"'), '-crash-report-folder', ('"' + $logs + '"'), '-screen-fullscreen', '0', '-screen-width', '1600', '-screen-height', '900') + $Flags
    $p = Start-Process -FilePath $Exe -WorkingDirectory $ProjectRoot -ArgumentList $gameArgs -PassThru
    $null = $p.Handle      # keeps the exit code readable after the game closes
    Write-Host "  Game log: $log"
    if ($Wait) { $p.WaitForExit(); return $p.ExitCode }
    return 0
}

$mode = $Mode.ToLowerInvariant()
$selfTest = $mode -eq 'test' -or ($mode -eq 'houses' -and $Name -eq 'test')
if ($mode -in @('help', '-h', '--help', '/?', '-help')) { Show-Help; exit 0 }
$saveDir = Join-Path $Planner 'TestSave'
$flags = @('-sidneyTownPlanner', '-sidneySaveDir', ('"' + $saveDir + '"'))
switch ($mode) {
    ''      { }
    'build' { }
    'new'   { $flags += @('-sidneyPlannerState', 'new') }
    'load'  { if (-not $Name) { Write-Host '  dev load <name>: which proposal?' -ForegroundColor Yellow; exit 1 }; $flags += @('-sidneyPlannerLoad', ('"' + $Name + '"')) }
    'test'  { $flags = @('-sidneyTownPlannerTest', '-sidneySaveDir', ('"' + (Join-Path $Planner 'SelfTest\TestSave') + '"')) }
    'houses' {
        if ($Name -eq 'test') { $flags = @('-sidneyTownPlanner', '-sidneyPlannerHousesTest', '-sidneySaveDir', ('"' + (Join-Path $Planner 'Houses\SelfTest\TestSave') + '"')) }
        elseif ($Name) { Write-Host "  dev houses: unknown option '$Name' (use 'dev houses' or 'dev houses test')." -ForegroundColor Yellow; exit 1 }
        else { $flags += @('-sidneyPlannerView', 'houses') }
    }
    default { Write-Host "  Unknown option '$Mode'." -ForegroundColor Yellow; Show-Help; exit 1 }
}

# ---- make sure the local game contains dev mode
if ($mode -eq 'build') {
    if (-not (Invoke-Build)) { exit 1 }
} elseif (-not (Test-BuildHasPlanner)) {
    if (Test-Path -LiteralPath $Exe) { Write-Host '  Your local build is older than dev mode, so it is rebuilt once.' -ForegroundColor Yellow }
    else { Write-Host '  There is no local build yet, so it is built once.' -ForegroundColor Yellow }
    if (-not (Invoke-Build)) { exit 1 }
} else {
    $newer = Get-NewerScripts
    if ($newer.Count -gt 0 -and $selfTest) {
        # the check must run the current code: rebuild without asking
        Write-Host ("  {0} game script(s) changed after this build (e.g. {1}): rebuilding before the test." -f $newer.Count, $newer[0].Name) -ForegroundColor Yellow
        if (-not (Invoke-Build)) { exit 1 }
    } elseif ($newer.Count -gt 0) {
        Write-Host ("  {0} game script(s) changed after this build (e.g. {1})." -f $newer.Count, $newer[0].Name) -ForegroundColor Yellow
        Write-Host '  Press B to rebuild first (several minutes), or wait / press P to play the current build.'
        & choice.exe /c PB /n /t 8 /d P /m '  P plays now, B rebuilds: ' | Out-Null
        if ($LASTEXITCODE -eq 2) { if (-not (Invoke-Build)) { exit 1 } }
    }
}

Write-Host ''
if ($selfTest) {
    Write-Host '  Running the dev-mode self test in the game (it closes itself when done)...' -ForegroundColor Green
    $code = Start-Game -Flags $flags -Wait
    $report = if ($mode -eq 'houses') { Join-Path $Planner 'Houses\SelfTest\report.txt' } else { Join-Path $Planner 'SelfTest\report.txt' }
    if (Test-Path -LiteralPath $report) { Get-Content -LiteralPath $report | ForEach-Object { Write-Host "  $_" } } else { Write-Host '  No report was written; see the game log.' -ForegroundColor Yellow }
    Write-Host "  Exit code: $code"
    exit $code
}
if ($mode -eq 'houses') { Write-Host '  Starting Sidney Harbour in dev mode on the Houses view (F6). Press F1 in the game for the controls.' -ForegroundColor Green }
else { Write-Host '  Starting Sidney Harbour in dev mode. Press F1 in the game for the controls.' -ForegroundColor Green }
[void](Start-Game -Flags $flags)
exit 0
