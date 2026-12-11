# Itch.cmd: publish the latest SidneyHarbourMain to itch.io in one go.
#
#   1. checks this PC (Unity closed, nothing uncommitted, butler signed in)
#   2. fast-forwards SidneyHarbourMain to GitHub
#   3. picks the next version number (one above what itch.io has)
#   4. builds the release, checks it, uploads it (Tools\release.ps1)
#
# It never commits, pushes to GitHub, merges, stashes, resets or discards. If git is not in a state where a
# plain fast-forward works, it stops and says why.
param(
    [string]$Target = 'rafaelalvizo/sidneyharbouronline',   # itch.io account/game
    [string]$Branch = 'SidneyHarbourMain',
    [switch]$Force,        # publish even when this commit is already the one on itch.io
    [switch]$Yes,          # do not ask before building and uploading
    [switch]$CheckOnly     # stop after the checks: nothing is built or uploaded
)
$ErrorActionPreference = 'Stop'
$projectRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$releaseRoot = Join-Path $projectRoot 'Builds\Release'
$published = Join-Path $releaseRoot 'published.txt'
$butler = Join-Path $projectRoot '..\Toolchain\butler\butler.exe'
$creds = Join-Path $projectRoot '..\Toolchain\butler\butler_creds'

function Stop-With([string]$why) { Write-Host ''; Write-Host "  STOPPED: $why" -ForegroundColor Yellow; exit 1 }
function Step([string]$text) { Write-Host ''; Write-Host "  $text" -ForegroundColor Cyan }
function Repo { & git.exe -C $projectRoot @args }

# ---- 1. this PC
Step '1/4  Checking this PC'
if (-not (Test-Path -LiteralPath $butler)) { Stop-With "butler (the itch.io uploader) is not at $butler. See Docs\RELEASE.md." }
if (-not (Test-Path -LiteralPath $creds)) { Stop-With "butler is not signed in to itch.io. Run once:`n    `"$butler`" -i `"$creds`" login" }
$lock = Join-Path $projectRoot 'Temp\UnityLockfile'
if (Test-Path -LiteralPath $lock) {
    if (Get-Process -Name Unity -ErrorAction SilentlyContinue) { Stop-With 'Unity has this project open. Close Unity, then run Itch.cmd again.' }
    # Unity is gone, so this file is left over from a closed editor. Take it exclusively, then delete it.
    $lockHandle = $null
    try {
        $lockHandle = [System.IO.FileStream]::new(
            $lock, [System.IO.FileMode]::Open, [System.IO.FileAccess]::ReadWrite,
            [System.IO.FileShare]::None, 4096, [System.IO.FileOptions]::DeleteOnClose)
    } catch [System.IO.FileNotFoundException] {
    } catch {
        Stop-With "Cannot clear the leftover Unity lock file. Close Unity and check access to ${lock}: $($_.Exception.Message)"
    } finally {
        if ($null -ne $lockHandle) { $lockHandle.Dispose() }
    }
    Write-Host '       Cleared a leftover Unity lock file (Unity is not running).'
}
$current = (Repo rev-parse --abbrev-ref HEAD).Trim()
if ($current -ne $Branch) { Stop-With "You are on branch '$current'. Itch.cmd publishes ${Branch}: switch to it first (git checkout $Branch)." }
# Reports/ only holds build logs, so it does not count as unfinished work.
$dirty = @(Repo status --porcelain -- . ':(exclude)Reports' | Where-Object { $_ })
if ($dirty.Count -gt 0) {
    Stop-With ("$($dirty.Count) file(s) here are not committed, and a release is built from committed files only:`n    " + (($dirty | Select-Object -First 8) -join "`n    "))
}
Write-Host '       Unity is closed, butler is signed in, nothing uncommitted.'

# ---- 2. latest main
Step "2/4  Getting the latest $Branch from GitHub"
$ErrorActionPreference = 'Continue'      # git and butler write notes to stderr; only their exit codes matter from here on
Repo fetch --quiet origin $Branch 2>$null
if ($LASTEXITCODE -ne 0) { Stop-With 'Could not reach GitHub (git fetch failed). Check the internet connection.' }
$before = (Repo rev-parse --short HEAD).Trim()
Repo merge --ff-only --quiet "origin/$Branch" 2>$null | Out-Null
if ($LASTEXITCODE -ne 0) { Stop-With "Your local $Branch cannot simply be moved forward to GitHub's (it has its own commits, or a changed file is in the way). Nothing was changed. Sort that out in git, then run Itch.cmd again." }
$commit = (Repo rev-parse --short HEAD).Trim()
$subject = (Repo log -1 --format=%s).Trim()
if ($before -eq $commit) { Write-Host "       Already up to date: $commit  $subject" } else { Write-Host "       Updated $before -> $commit  $subject" }

$last = @{}
if (Test-Path -LiteralPath $published) { Get-Content -LiteralPath $published | ForEach-Object { if ($_ -match '^(\w+)=(.*)$') { $last[$Matches[1]] = $Matches[2] } } }
if ($last['commit'] -eq $commit -and -not $Force) {
    Write-Host ''
    Write-Host "  Nothing to do: itch.io already has this commit ($commit) as version $($last['version'])." -ForegroundColor Green
    Write-Host '  (To publish it again anyway: powershell -File Tools\itch.ps1 -Force)'
    exit 0
}

# ---- 3. next version: one above the highest of itch.io, the last one published from here, and the project's own
Step '3/4  Choosing the version number'
$known = @()
$status = & $butler -i $creds status "${Target}:windows" 2>$null | Out-String
if ($LASTEXITCODE -ne 0) { Stop-With "itch.io did not answer for $Target (butler status failed):`n$status" }
$known += [regex]::Matches($status, '\b\d+\.\d+\.\d+\b') | ForEach-Object { $_.Value }
if ($last['version']) { $known += $last['version'] }
$settings = Get-Content -LiteralPath (Join-Path $projectRoot 'ProjectSettings\ProjectSettings.asset') -Raw
if ($settings -match '(?m)^\s*bundleVersion:\s*(\d+\.\d+\.\d+)\s*$') { $known += $Matches[1] }
$highest = $known | ForEach-Object { [version]$_ } | Sort-Object | Select-Object -Last 1
if (-not $highest) { Stop-With 'Could not work out the current version.' }
$next = '{0}.{1}.{2}' -f $highest.Major, $highest.Minor, ($highest.Build + 1)
Write-Host "       Latest so far is $highest. This release will be $next."

if ($CheckOnly) { Write-Host ''; Write-Host "  Check only: would build $commit as $next and upload it to $Target. Nothing was built or uploaded." -ForegroundColor Green; exit 0 }

if (-not $Yes) {
    Write-Host ''
    Write-Host "  About to build $Branch ($commit) as version $next and upload it to itch.io ($Target)." -ForegroundColor White
    Write-Host '  Players get it as an update. The build takes about 11 minutes, then the upload.'
    $answer = Read-Host '  Type Y and press Enter to go ahead (anything else cancels)'
    if ($answer -notmatch '^[Yy]') { Write-Host '  Cancelled. Nothing was built or uploaded.'; exit 0 }
}

# ---- 4. build, check, upload
Step "4/4  Building and uploading $next"
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'release.ps1') -ReleaseVersion $next -Push $Target
if ($LASTEXITCODE -ne 0) { Stop-With 'The release did not finish (see the message above). Nothing new is on itch.io unless the upload line says "Published".' }
New-Item -ItemType Directory -Force -Path $releaseRoot | Out-Null
@("version=$next", "commit=$commit", "when=$((Get-Date).ToString('s'))") | Set-Content -LiteralPath $published -Encoding ascii

Write-Host ''
Write-Host "  DONE: version $next ($commit) is on itch.io." -ForegroundColor Green
Write-Host '  itch.io needs a few minutes to process it; then the itch app updates players by itself.'
exit 0
