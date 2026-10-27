param(
    [string]$UnityPath = '',
    [string]$Branch = 'SidneyHarbourMain',
    [switch]$FullPlayer
)
# Pull SidneyHarbourMain, then rebuild Builds\Windows\SidneyHarbor.exe from the Sidney scene.
# HarborBuild.BuildAll writes a different scene to that same exe, so this uses PlayerOnly.
$ErrorActionPreference = 'Stop'
$projectRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
Set-Location $projectRoot

function Stop-Update([string]$Message) {
    Write-Host ''
    Write-Host $Message
    exit 1
}

$dirty = @(git status --porcelain)
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
if ($dirty.Count -gt 0) {
    Write-Host 'Uncommitted changes:'
    $dirty | ForEach-Object { Write-Host "  $_" }
    Stop-Update 'Commit or set aside those changes, then run Update.cmd again.'
}

if (-not $UnityPath) {
    $UnityPath = [System.IO.Path]::GetFullPath((Join-Path $projectRoot '..\Toolchain\UnityPortable\Editor\Unity.exe'))
}
if (-not (Test-Path -LiteralPath $UnityPath)) {
    Stop-Update @"
Unity editor not found at:
  $UnityPath
Install Unity 6000.6.4f1 there, or run:
  powershell -ExecutionPolicy Bypass -File Tools\update.ps1 -UnityPath "C:\Path\To\Unity.exe"
"@
}

$lock = Join-Path $projectRoot 'Temp\UnityLockfile'
if (Test-Path -LiteralPath $lock) {
    if (Get-Process -Name Unity -ErrorAction SilentlyContinue) {
        Stop-Update 'A Unity editor is running and this project has a lock file. Close Unity, then run Update.cmd again.'
    }
    $lockHandle = $null
    try {
        # Delete only after gaining exclusive access, and keep that access until
        # deletion so another editor cannot acquire the lock between these steps.
        $lockHandle = [System.IO.FileStream]::new(
            $lock, [System.IO.FileMode]::Open, [System.IO.FileAccess]::ReadWrite,
            [System.IO.FileShare]::None, 4096, [System.IO.FileOptions]::DeleteOnClose)
    } catch [System.IO.FileNotFoundException] {
        # Unity may have finished closing since the existence check.
    } catch {
        Stop-Update "Cannot clear the Unity lock file. Close Unity and check access to ${lock}: $($_.Exception.Message)"
    } finally {
        if ($null -ne $lockHandle) { $lockHandle.Dispose() }
    }
    Write-Host 'Cleared a stale Unity lock file.'
}

Write-Host "Fetching $Branch..."
git fetch origin
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
git checkout $Branch
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
$before = (git rev-parse HEAD).Trim()
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
git pull --ff-only origin $Branch
if ($LASTEXITCODE -ne 0) {
    Stop-Update "Could not fast-forward $Branch. Local commits and origin have diverged. Push or set those commits aside, then run Update.cmd again."
}
$after = (git rev-parse HEAD).Trim()
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Write-Host "SidneyHarbourMain is $after"

$play = Join-Path $projectRoot 'Play.cmd'
if (-not (Test-Path -LiteralPath $play)) {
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
    echo The Windows build has not been generated. Double-click Update.cmd first.
    pause
)
'@ | Set-Content -LiteralPath $play -Encoding ascii
    Write-Host 'Created Play.cmd'
}

$exe = Join-Path $projectRoot 'Builds\Windows\SidneyHarbor.exe'
$needsBuild = $true
if ($before -eq $after -and (Test-Path -LiteralPath $exe)) {
    $commitTime = [datetimeoffset]::Parse((git log -1 --format=%cI).Trim())
    $exeTime = [datetimeoffset](Get-Item -LiteralPath $exe).LastWriteTime
    if ($exeTime -ge $commitTime) { $needsBuild = $false }
}
if (-not $needsBuild) {
    Write-Host 'Already up to date. Play.cmd will open this version.'
    exit 0
}

Write-Host 'Building the Windows game. This often takes several minutes.'
if ($FullPlayer) {
    $cache = Join-Path $projectRoot 'Library\PlayerDataCache'
    if (Test-Path -LiteralPath $cache) {
        Write-Host 'Clearing Library\PlayerDataCache so this packs the scene, not scripts only.'
        Remove-Item -LiteralPath $cache -Recurse -Force -ErrorAction SilentlyContinue
        if (Test-Path -LiteralPath $cache) {
            Stop-Update 'Could not delete Library\PlayerDataCache. Close Unity and run this again.'
        }
    } else {
        Write-Host 'Library\PlayerDataCache is already gone. Unity will pack a fresh player.'
    }
    Write-Host 'The exe date can stay old. New content lands in Builds\Windows\SidneyHarbor_Data.'
}
$started = Get-Date
$runner = Join-Path $PSScriptRoot 'run_unity_on_d.ps1'
$runnerArgs = @(
    '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $runner,
    '-Method', 'SidneyHarbor.EditorTools.SidneyGameBuilder.PlayerOnly',
    '-LowMemory',
    '-LogDir', 'LocalToolData/Update', '-LogName', 'player.log',
    '-UnityPath', $UnityPath
)
if ($FullPlayer) { $runnerArgs += '-ForceFullPlayer' }
& powershell.exe @runnerArgs
$code = $LASTEXITCODE
$report = Join-Path $projectRoot 'Reports\Sidney\player-build.txt'
$log = Join-Path $projectRoot 'LocalToolData\Update\player.log'
$reportText = ''
if (Test-Path -LiteralPath $report) { $reportText = Get-Content -LiteralPath $report -Raw }
$reportFresh = (Test-Path -LiteralPath $report) -and ((Get-Item -LiteralPath $report).LastWriteTime -ge $started.AddSeconds(-30))
$built = $code -eq 0 -and $reportFresh -and $reportText -match 'player build: Succeeded' -and $reportText -match '(?m)^OK\s*$'
if ($FullPlayer -and $built -and (Test-Path -LiteralPath $log) -and (Select-String -LiteralPath $log -Pattern 'Run script only build' -Quiet)) {
    Write-Host 'Unity still did a scripts-only player. The packed scene may be the previous one.'
    Write-Host 'Check the dates inside Builds\Windows\SidneyHarbor_Data.'
}
if (-not $built) {
    Write-Host ''
    Write-Host "Build failed (Unity exit $code)."
    if ($reportText) { Write-Host $reportText }
    if (Test-Path -LiteralPath $log) {
        Write-Host 'Last lines of the Unity log:'
        Get-Content -LiteralPath $log -Tail 20 | ForEach-Object { Write-Host "  $_" }
    }
    Stop-Update 'Play.cmd still opens the previous build. See LocalToolData\Update\player.log.'
}

git checkout -- 'Reports/Sidney/player-build.txt'
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Write-Host 'Build finished. Play.cmd will open this version.'
$left = @(git status --porcelain)
if ($left.Count -gt 0) {
    Write-Host 'Unity also changed tracked files:'
    $left | ForEach-Object { Write-Host "  $_" }
    Write-Host 'You can play now. The next Update.cmd will stop until those files are committed or discarded.'
}
exit 0
