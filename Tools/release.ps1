# Builds the public release of Sidney Harbour into Builds\Release\windows and, only when asked with -Push,
# uploads it to itch.io with butler.  See Docs/RELEASE.md.
#
#   powershell -ExecutionPolicy Bypass -File Tools\release.ps1                            # build and check only
#   powershell -ExecutionPolicy Bypass -File Tools\release.ps1 -Push you/sidney-harbour   # build, check, upload
#
# The release is a separate build from Builds\Windows: that folder holds your own saves and sign-in
# (UserData) and must never be uploaded.  This script refuses to finish if anything personal is in the output.
param(
    [string]$Push = '',            # itch.io target "account/game"; empty = do not upload anything
    [switch]$AllowDirty,           # build from uncommitted files (for trying things out; can never be combined with -Push)
    [switch]$Full,                 # repack all game content from scratch (slow; use when a normal build looks stale)
    [string]$ReleaseVersion = '',         # release as this version instead of the project's own (Itch.cmd passes the next number)
    [switch]$SkipBuild,            # re-check (and upload) the release folder that is already there
    [string]$UnityPath = ''
)
$ErrorActionPreference = 'Stop'
$projectRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$releaseRoot = Join-Path $projectRoot 'Builds\Release'
$out = Join-Path $releaseRoot 'windows'
$exe = Join-Path $out 'SidneyHarbor.exe'
$stamp = Join-Path $releaseRoot 'built-from.txt'

if ($Push -and $AllowDirty) { throw '-AllowDirty builds are for testing only and cannot be uploaded. Commit your work, then run with -Push.' }
if ($Push -and $Push -notmatch '^[A-Za-z0-9_-]+/[A-Za-z0-9_-]+$') { throw "-Push expects account/game (for example yourname/sidney-harbour), not '$Push'." }

$settings = Get-Content -LiteralPath (Join-Path $projectRoot 'ProjectSettings\ProjectSettings.asset') -Raw
if ($settings -notmatch '(?m)^\s*bundleVersion:\s*(\S+)') { throw 'No bundleVersion in ProjectSettings.asset.' }
$version = $Matches[1]
if ($ReleaseVersion) {
    if ($ReleaseVersion -notmatch '^[0-9]+[.][0-9]+[.][0-9]+$') { throw "-ReleaseVersion expects three numbers like 0.3.3, not '$ReleaseVersion'." }
    $version = $ReleaseVersion
}
$commit = (& git -C $projectRoot rev-parse --short HEAD).Trim()
# Reports/ only holds build logs, so it does not count as unfinished work.
$dirty = @(& git -C $projectRoot status --porcelain -- . ':(exclude)Reports' | Where-Object { $_ })
if ($dirty.Count -gt 0 -and -not $AllowDirty) {
    throw ("A release is built from committed files only, and $($dirty.Count) file(s) are not committed:`n  " + (($dirty | Select-Object -First 10) -join "`n  ") + "`nCommit them (or pass -AllowDirty for a test build that cannot be uploaded).")
}
$source = if ($dirty.Count -gt 0) { "$commit+uncommitted" } else { $commit }
Write-Host "Sidney Harbour $version ($source)"

if (-not $SkipBuild) {
    $lock = Join-Path $projectRoot 'Temp\UnityLockfile'
    if (Test-Path -LiteralPath $lock) {
        if (Get-Process -Name Unity -ErrorAction SilentlyContinue) { throw 'Unity has this project open. Close Unity first.' }
        $lockHandle = $null
        try {
            $lockHandle = [System.IO.FileStream]::new(
                $lock, [System.IO.FileMode]::Open, [System.IO.FileAccess]::ReadWrite,
                [System.IO.FileShare]::None, 4096, [System.IO.FileOptions]::DeleteOnClose)
        } catch [System.IO.FileNotFoundException] {
        } catch {
            throw "Cannot clear the leftover Unity lock file. Close Unity and check access to ${lock}: $($_.Exception.Message)"
        } finally {
            if ($null -ne $lockHandle) { $lockHandle.Dispose() }
        }
        Write-Host 'Cleared a leftover Unity lock file (Unity is not running).'
    }
    # Only ever delete our own output folder.
    if (Test-Path -LiteralPath $out) {
        $target = (Resolve-Path -LiteralPath $out).Path
        if (-not $target.StartsWith($releaseRoot + '\', [StringComparison]::OrdinalIgnoreCase)) { throw "Refusing to delete $target" }
        Remove-Item -LiteralPath $target -Recurse -Force
    }
    if (Test-Path -LiteralPath $stamp) { Remove-Item -LiteralPath $stamp -Force }
    $unityArgs = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $PSScriptRoot 'run_unity_on_d.ps1'),
        '-Method', 'SidneyHarbor.EditorTools.SidneyGameBuilder.Release', '-LowMemory', '-LogDir', 'LocalToolData/Logs', '-LogName', 'release-unity.log', '-ShowProgress')
    if ($Full) { $unityArgs += '-ForceFullPlayer' }
    if ($UnityPath) { $unityArgs += @('-UnityPath', $UnityPath) }
    $env:SIDNEY_RELEASE_VERSION = $ReleaseVersion      # empty = the project's own version
    try { & powershell @unityArgs; $code = $LASTEXITCODE } finally { $env:SIDNEY_RELEASE_VERSION = $null }
    $report = Join-Path $releaseRoot 'release-build.txt'
    $lines = @(); if (Test-Path -LiteralPath $report) { $lines = @(Get-Content -LiteralPath $report) }
    if ($code -ne 0 -or $lines.Count -eq 0 -or $lines[-1] -ne 'OK' -or -not (Test-Path -LiteralPath $exe)) {
        throw ("The release build failed (Unity exit $code). See LocalToolData\Logs\release-unity.log.`n" + ($lines -join "`n"))
    }
    if ($lines -notcontains "version $version") { throw "The build did not come out as version $version. See Builds/Release/release-build.txt." }
    # Unity re-saves the project settings with other line endings while building. When nothing in the file
    # really changed, put git's own copy back so the project is left exactly as it was.
    $settingsFile = 'ProjectSettings/ProjectSettings.asset'
    $ErrorActionPreference = 'Continue'
    & git -C $projectRoot diff --quiet -- $settingsFile 2>$null
    if ($LASTEXITCODE -eq 0) { & git -C $projectRoot checkout -q -- $settingsFile 2>$null }
    $ErrorActionPreference = 'Stop'
    # Remember exactly what this folder was built from, so a later -SkipBuild -Push cannot publish something else.
    @("version=$version", "source=$source") | Set-Content -LiteralPath $stamp -Encoding ascii
}
if (-not (Test-Path -LiteralPath $exe)) { throw "No release build at $exe. Run without -SkipBuild." }
$built = @(); if (Test-Path -LiteralPath $stamp) { $built = @(Get-Content -LiteralPath $stamp) }
$builtClean = ($built -contains "version=$version") -and ($built -contains "source=$commit")

# ---- finish the folder
# Unity's debugging side-folders are not part of the game.
foreach ($where in @($releaseRoot, $out)) {
    Get-ChildItem -LiteralPath $where -Directory | Where-Object { $_.Name -match '_DoNotShip$|_ButDontShipItWithYourGame$' } | Remove-Item -Recurse -Force
}
Get-ChildItem -LiteralPath $out -Recurse -File -Filter '*.pdb' | Remove-Item -Force
Copy-Item -LiteralPath (Join-Path $projectRoot 'ATTRIBUTIONS.md') -Destination $out -Force
# The itch app starts the game with this.
@('[[actions]]', 'name = "play"', 'path = "SidneyHarbor.exe"') | Set-Content -LiteralPath (Join-Path $out '.itch.toml') -Encoding ascii
@("version=$version", "commit=$commit") | Set-Content -LiteralPath (Join-Path $out 'version.txt') -Encoding ascii

# ---- safety checks: nothing personal, and really the release flavour
$problems = @()
$bannedFolders = '^(UserData|RuntimeData|accounts|Reports|LocalToolData)$'
$bannedFiles = '^(.*\.local\.txt|\.env.*|sidney_account\.json|sidney_save.*\.json|sidney_settings\.json|sidney_restriction\.json|Play\.cmd|build-info\.txt|.*\.log)$'
foreach ($item in Get-ChildItem -LiteralPath $out -Recurse -Force) {
    if ($item.PSIsContainer) { if ($item.Name -match $bannedFolders) { $problems += "folder that must not ship: $($item.FullName)" } }
    elseif ($item.Name -match $bannedFiles) { $problems += "file that must not ship: $($item.FullName)" }
}
$dll = Join-Path $out 'SidneyHarbor_Data\Managed\Assembly-CSharp.dll'
if (Test-Path -LiteralPath $dll) {
    $text = [System.Text.Encoding]::GetEncoding(28591).GetString([System.IO.File]::ReadAllBytes($dll))
    if (-not $text.Contains('SidReleaseGuard')) { $problems += 'this is not a release build (SIDNEY_RELEASE was not applied): saves would sit beside the game and development switches would work' }
} else { $problems += "cannot find $dll to confirm this is a release build" }
if ($problems.Count -gt 0) { throw ("The release folder failed its checks and must not be uploaded:`n  " + ($problems -join "`n  ")) }

$size = [Math]::Round(((Get-ChildItem -LiteralPath $out -Recurse -File | Measure-Object Length -Sum).Sum / 1MB))
Write-Host "Release folder passed its checks: $out ($size MB)"

if (-not $Push) {
    Write-Host 'Nothing was uploaded. To publish this folder: Tools\release.ps1 -SkipBuild -Push account/game'
    exit 0
}
if (-not $builtClean) { throw "The release folder was not built from the current commit ($commit, version $version) with everything committed. Build again without -SkipBuild." }
# butler: the copy beside the project (../Toolchain/butler, with its sign-in kept there too), else the one on PATH.
$butler = Join-Path $projectRoot '..\Toolchain\butler\butler.exe'
$butlerArgs = @()
if (Test-Path -LiteralPath $butler) {
    $creds = Join-Path (Split-Path $butler) 'butler_creds'
    if (-not (Test-Path -LiteralPath $creds)) { throw "butler is not signed in. Run once: `"$butler`" -i `"$creds`" login" }
    $butlerArgs = @('-i', $creds)
} elseif (Get-Command butler -ErrorAction SilentlyContinue) { $butler = 'butler' }
else { throw 'butler (the itch.io uploader) was not found. Install it from https://itch.io/docs/butler/ and run "butler login" once.' }
Write-Host "Uploading $version to ${Push}:windows ..."
& $butler @butlerArgs push $out "${Push}:windows" --userversion $version
if ($LASTEXITCODE -ne 0) { throw "butler push failed ($LASTEXITCODE)." }
Write-Host "Published $version. The itch app will offer the update to players."
