param(
    [string]$UnityPath = '',
    [string]$Branch = ''
)
# Build Builds\Windows\SidneyHarbor.exe from a chosen branch, or from the current
# working tree (including uncommitted files). Unlike Update.cmd, this does not
# switch you to SidneyHarbourMain.
$ErrorActionPreference = 'Stop'
$projectRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
Set-Location $projectRoot

function Stop-Branch([string]$Message) {
    Write-Host ''
    Write-Host $Message
    exit 1
}

function Write-PlayCmdIfMissing {
    $play = Join-Path $projectRoot 'Play.cmd'
    if (Test-Path -LiteralPath $play) { return }
    @'
@echo off
cd /d "%~dp0"
if exist "Builds\Windows\SidneyHarbor.exe" (
    if not exist "LocalToolData\PlayerTemp" mkdir "LocalToolData\PlayerTemp"
    if not exist "LocalToolData\PlayerLogs" mkdir "LocalToolData\PlayerLogs"
    set "TEMP=%~dp0LocalToolData\PlayerTemp"
    set "TMP=%~dp0LocalToolData\PlayerTemp"
    start "" "Builds\Windows\SidneyHarbor.exe" -logFile "%~dp0LocalToolData\PlayerLogs\player.log" -crash-report-folder "%~dp0LocalToolData\PlayerLogs"
) else (
    echo The Windows build has not been generated. Double-click Update.cmd or Branch.cmd first.
    pause
)
'@ | Set-Content -LiteralPath $play -Encoding ascii
    Write-Host 'Created Play.cmd'
}

function Write-BuildInfo([string]$Name, [string]$Commit, [bool]$Dirty) {
    $dir = Join-Path $projectRoot 'Builds\Windows'
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
    @(
        "branch=$Name"
        "commit=$Commit"
        "dirty=$(if ($Dirty) { '1' } else { '0' })"
        "built=$((Get-Date).ToString('o'))"
    ) | Set-Content -LiteralPath (Join-Path $dir 'build-info.txt') -Encoding ascii
}

function Start-BuiltGame([string]$Name, [string]$Commit) {
    $dir = Join-Path $projectRoot 'Builds\Windows'
    $exe = Join-Path $dir 'SidneyHarbor.exe'
    $data = Join-Path $dir 'SidneyHarbor_Data\globalgamemanagers'
    if (-not (Test-Path -LiteralPath $exe)) {
        Stop-Branch "Cannot open the game: $exe is missing."
    }
    if (-not (Test-Path -LiteralPath $data)) {
        Stop-Branch 'Cannot open the game: SidneyHarbor_Data is missing. The branch build did not finish.'
    }
    $infoPath = Join-Path $dir 'build-info.txt'
    if (Test-Path -LiteralPath $infoPath) {
        $stamp = @{}
        Get-Content -LiteralPath $infoPath | ForEach-Object {
            $pair = $_.Split('=', 2)
            if ($pair.Length -eq 2) { $stamp[$pair[0]] = $pair[1] }
        }
        if ($stamp['branch'] -and $stamp['branch'] -ne $Name) {
            Stop-Branch "Build on disk is $($stamp['branch']), not $Name. Run Branch.cmd again."
        }
        if ($stamp['commit'] -and $stamp['commit'] -ne $Commit -and $stamp['dirty'] -eq '0') {
            Stop-Branch "Build on disk is commit $($stamp['commit']), not $Commit. Run Branch.cmd again."
        }
    }
    $logs = Join-Path $projectRoot 'LocalToolData\PlayerLogs'
    $temp = Join-Path $projectRoot 'LocalToolData\PlayerTemp'
    New-Item -ItemType Directory -Force -Path $logs, $temp | Out-Null
    $env:TEMP = $temp
    $env:TMP = $temp
    Write-Host "Starting $Name ($Commit)"
    Write-Host "  $exe"
    $proc = Start-Process -FilePath $exe -WorkingDirectory $dir -ArgumentList @(
        '-logFile', (Join-Path $logs 'player.log'),
        '-crash-report-folder', $logs
    ) -PassThru
    if (-not $proc) {
        Stop-Branch 'Windows did not start SidneyHarbor.exe.'
    }
}

function Ask-OpenGame([string]$Name, [string]$Commit) {
    Write-Host ''
    Write-Host "Build ready: $Name ($Commit)"
    Write-Host 'Open this game now?'
    Write-Host '  1) Yes'
    Write-Host '  2) No'
    while ($true) {
        $ans = (Read-Host '1 or 2').Trim()
        if ($ans -eq '1') { Start-BuiltGame $Name $Commit; return $true }
        if ($ans -eq '2') { Write-Host 'Not opening the game.'; return $false }
        Write-Host 'Type 1 for Yes or 2 for No.'
    }
}

function DataStamp {
    $latest = [datetime]::MinValue
    foreach ($rel in @(
            'SidneyHarbor_Data\globalgamemanagers',
            'SidneyHarbor_Data\level0',
            'SidneyHarbor_Data\sharedassets0.assets',
            'SidneyHarbor_Data\resources.assets'
        )) {
        $p = Join-Path $projectRoot (Join-Path 'Builds\Windows' $rel)
        if (Test-Path -LiteralPath $p) {
            $t = (Get-Item -LiteralPath $p).LastWriteTimeUtc
            if ($t -gt $latest) { $latest = $t }
        }
    }
    if ($latest -gt [datetime]::MinValue) { return $latest }
    $exe = Join-Path $projectRoot 'Builds\Windows\SidneyHarbor.exe'
    if (Test-Path -LiteralPath $exe) { return (Get-Item -LiteralPath $exe).LastWriteTimeUtc }
    return [datetime]::MinValue
}

function Clear-PlayerIncrementalCache {
    $cache = Join-Path $projectRoot 'Library\PlayerDataCache'
    if (-not (Test-Path -LiteralPath $cache)) { return }
    Write-Host 'Clearing Unity player cache so this packs the scene, not scripts only.'
    Remove-Item -LiteralPath $cache -Recurse -Force -ErrorAction SilentlyContinue
}

if (-not $UnityPath) {
    $UnityPath = [System.IO.Path]::GetFullPath((Join-Path $projectRoot '..\Toolchain\UnityPortable\Editor\Unity.exe'))
}
if (-not (Test-Path -LiteralPath $UnityPath)) {
    Stop-Branch @"
Unity editor not found at:
  $UnityPath
Install Unity 6000.6.4f1 there, or run:
  powershell -ExecutionPolicy Bypass -File Tools\branch.ps1 -UnityPath "C:\Path\To\Unity.exe"
"@
}

$lock = Join-Path $projectRoot 'Temp\UnityLockfile'
if (Test-Path -LiteralPath $lock) {
    Stop-Branch 'Unity already has this project open. Close Unity, then run Branch.cmd again.'
}

$current = (git branch --show-current).Trim()
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
$dirty = @(git status --porcelain)
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "Fetching branch list..."
git fetch origin --prune
if ($LASTEXITCODE -ne 0) { Write-Host 'Fetch failed; showing local branches only.' }

$names = [System.Collections.Generic.List[string]]::new()
$seen = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
function Add-Name([string]$Name) {
    if (-not $Name) { return }
    if ($Name -eq 'HEAD' -or $Name -eq 'origin/HEAD') { return }
    if ($Name.StartsWith('origin/')) { $Name = $Name.Substring(7) }
    if ($seen.Add($Name)) { [void]$names.Add($Name) }
}
Add-Name $current
git branch --format='%(refname:short)' | ForEach-Object { Add-Name $_.Trim() }
git branch -r --format='%(refname:short)' | ForEach-Object { Add-Name $_.Trim() }
$names.Sort([StringComparer]::OrdinalIgnoreCase)

$wantCurrentTree = $false
$target = $Branch.Trim()
if ($target -eq '.' -or $target -eq 'current') { $target = $current; $wantCurrentTree = $true }

if (-not $target) {
    Write-Host ''
    Write-Host "Update.cmd always pulls and builds SidneyHarbourMain."
    Write-Host "Branch.cmd builds the branch you pick, so Play.cmd shows that work."
    Write-Host ''
    Write-Host "You are on: $current"
    if ($dirty.Count -gt 0) {
        Write-Host ("Uncommitted files: {0} (Enter keeps these in the build)" -f $dirty.Count)
    } else {
        Write-Host 'Working tree is clean.'
    }
    Write-Host ''
    Write-Host '  [Enter]  Build this working tree now (current branch, including uncommitted files)'
    for ($i = 0; $i -lt $names.Count; $i++) {
        $mark = if ($names[$i] -eq $current) { '  (current)' } else { '' }
        Write-Host ("  {0,2}) {1}{2}" -f ($i + 1), $names[$i], $mark)
    }
    Write-Host ''
    $choice = Read-Host 'Branch number, or Enter for this working tree'
    if ([string]::IsNullOrWhiteSpace($choice)) {
        $target = $current
        $wantCurrentTree = $true
    } else {
        $n = 0
        if (-not [int]::TryParse($choice.Trim(), [ref]$n) -or $n -lt 1 -or $n -gt $names.Count) {
            Stop-Branch 'That was not a number from the list.'
        }
        $target = $names[$n - 1]
        $wantCurrentTree = ($target -eq $current)
    }
}

if ($wantCurrentTree -or $target -eq $current) {
    Write-Host "Building current working tree on $current."
    if ($dirty.Count -gt 0) {
        Write-Host 'Includes uncommitted files:'
        $dirty | Select-Object -First 20 | ForEach-Object { Write-Host "  $_" }
        if ($dirty.Count -gt 20) { Write-Host ("  ... {0} more" -f ($dirty.Count - 20)) }
    }
} else {
    if ($dirty.Count -gt 0) {
        Write-Host 'Uncommitted changes:'
        $dirty | ForEach-Object { Write-Host "  $_" }
        Stop-Branch "Cannot switch to $target with uncommitted files. Press Enter in the menu to build this working tree, or commit / stash first."
    }
    Write-Host "Checking out $target..."
    git checkout $target
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    git pull --ff-only origin $target
    if ($LASTEXITCODE -ne 0) {
        Write-Host "Could not fast-forward $target from origin. Building the local commit instead."
    }
    $current = (git branch --show-current).Trim()
    $dirty = @(git status --porcelain)
}

$commit = (git rev-parse --short HEAD).Trim()
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Write-PlayCmdIfMissing

$info = Join-Path $projectRoot 'Builds\Windows\build-info.txt'
$needsBuild = $true
if ($dirty.Count -eq 0 -and (Test-Path -LiteralPath $info) -and ((DataStamp) -gt [datetime]::MinValue)) {
    $stamp = @{}
    Get-Content -LiteralPath $info | ForEach-Object {
        $pair = $_.Split('=', 2)
        if ($pair.Length -eq 2) { $stamp[$pair[0]] = $pair[1] }
    }
    if ($stamp['branch'] -eq $current -and $stamp['commit'] -eq $commit -and $stamp['dirty'] -eq '0') {
        $needsBuild = $false
    }
}
if ($dirty.Count -gt 0) { $needsBuild = $true }

if (-not $needsBuild) {
    Write-Host "Already built $current at $commit."
    Write-Host "If the world looks old, delete Builds\Windows\build-info.txt and run Branch.cmd again."
    [void](Ask-OpenGame $current $commit)
    exit 0
}

$beforeData = DataStamp
Clear-PlayerIncrementalCache
Write-Host "Building Windows game from $current ($commit). This often takes several minutes."
Write-Host "Full scene rebuild (not scripts-only). The SidneyHarbor.exe date can stay old; watch SidneyHarbor_Data."
$started = Get-Date
$runner = Join-Path $PSScriptRoot 'run_unity_on_d.ps1'
& powershell.exe -NoProfile -ExecutionPolicy Bypass -File $runner -Method 'SidneyHarbor.EditorTools.SidneyGameBuilder.PlayerOnly' -LowMemory -ForceFullPlayer -LogDir 'LocalToolData/Update' -LogName 'player.log' -UnityPath $UnityPath
$code = $LASTEXITCODE
$report = Join-Path $projectRoot 'Reports\Sidney\player-build.txt'
$log = Join-Path $projectRoot 'LocalToolData\Update\player.log'
$reportText = ''
if (Test-Path -LiteralPath $report) { $reportText = Get-Content -LiteralPath $report -Raw }
$reportFresh = (Test-Path -LiteralPath $report) -and ((Get-Item -LiteralPath $report).LastWriteTime -ge $started.AddSeconds(-30))
$built = $code -eq 0 -and $reportFresh -and $reportText -match 'player build: Succeeded' -and $reportText -match '(?m)^OK\s*$'
$scriptsOnly = (Test-Path -LiteralPath $log) -and (Select-String -LiteralPath $log -Pattern 'Run script only build' -Quiet)
$afterData = DataStamp
if ($built -and $scriptsOnly) {
    Write-Host 'Unity still did a scripts-only player. The packed scene may be the previous one.'
}
if ($built -and $afterData -le $beforeData) {
    Write-Host "SidneyHarbor_Data timestamps did not move. If the world looks old, run Branch.cmd again."
}
if (-not $built) {
    Write-Host ''
    Write-Host "Build failed (Unity exit $code)."
    if ($reportText) { Write-Host $reportText }
    if (Test-Path -LiteralPath $log) {
        Write-Host 'Last lines of the Unity log:'
        Get-Content -LiteralPath $log -Tail 20 | ForEach-Object { Write-Host "  $_" }
    }
    Stop-Branch 'Play.cmd still opens the previous build. See LocalToolData\Update\player.log.'
}

if (Test-Path -LiteralPath $report) {
    git checkout -- 'Reports/Sidney/player-build.txt' 2>$null
}
Write-BuildInfo $current $commit ($dirty.Count -gt 0)
Write-Host "Build finished: $current ($commit). Data stamped $afterData"
[void](Ask-OpenGame $current $commit)
exit 0
