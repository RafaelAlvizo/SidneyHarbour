# Actions for Global.cmd.
# Read-only git, plus the existing fast-forward update. No stash, reset, merge,
# rebase, clean, commit, or push. Windows builds stay in this clone's Builds\Windows.
# Branch builds refresh origin first and list only branches that exist there now.
param(
    [Parameter(Mandatory = $true)]
    [ValidateSet('Automatic', 'Status', 'CloseUnity', 'Update', 'BuildLocal', 'BuildBranch', 'Play', 'OpenUnity', 'Paths', 'Note')]
    [string]$Action,

    [switch]$Confirm
)

$ErrorActionPreference = 'Stop'
$ProjectRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
Set-Location -LiteralPath $ProjectRoot
try { $Host.UI.RawUI.WindowTitle = 'Sidney Harbour' } catch { }

function Write-Rule {
    Write-Host ('  ' + ('-' * 70)) -ForegroundColor DarkCyan
}

function Write-Head([string]$Text) {
    Write-Host ''
    Write-Host "  $Text" -ForegroundColor Cyan
    Write-Rule
}

function Write-Trouble {
    param([string[]]$Lines)
    Write-Host ''
    Write-Host '  WHAT TO DO' -ForegroundColor Yellow
    foreach ($line in $Lines) {
        if ([string]::IsNullOrEmpty($line)) {
            Write-Host ''
        } else {
            Write-Host "  $line" -ForegroundColor Yellow
        }
    }
}

function Get-RequiredUnityVersion {
    $path = Join-Path $ProjectRoot 'ProjectSettings\ProjectVersion.txt'
    if (Test-Path -LiteralPath $path) {
        foreach ($line in Get-Content -LiteralPath $path) {
            if ($line -match 'm_EditorVersion:\s*(\S+)') { return $Matches[1] }
        }
    }
    return '6000.6.4f1'
}

function Read-UnityPathSetting([string]$Path) {
    foreach ($line in Get-Content -LiteralPath $Path) {
        $trim = $line.Trim()
        if ($trim.Length -eq 0 -or $trim.StartsWith('#')) { continue }
        if ($trim -match '^(?i)UNITY_PATH\s*=\s*(.*)$') {
            return $Matches[1].Trim().Trim('"').Trim("'")
        }
    }
    return $null
}

function Get-HubEditorRoots {
    $bases = @()
    if ($env:ProgramFiles) { $bases += $env:ProgramFiles }
    if (${env:ProgramFiles(x86)}) { $bases += ${env:ProgramFiles(x86)} }
    if ($env:LOCALAPPDATA) { $bases += (Join-Path $env:LOCALAPPDATA 'Programs') }
    $roots = @()
    foreach ($base in $bases) {
        $roots += (Join-Path $base 'Unity\Hub\Editor')
    }
    return $roots
}

function New-UnityResult {
    param(
        [bool]$Found,
        [string]$Path,
        [string]$Source,
        [string]$Version,
        [string]$Warning,
        [string]$Reason,
        $Tried,
        $Others
    )
    [pscustomobject]@{
        Found   = $Found
        Path    = $Path
        Source  = $Source
        Version = $Version
        Warning = $Warning
        Reason  = $Reason
        Tried   = @($Tried)
        Others  = @($Others)
    }
}

function Resolve-UnityEditor {
    $version = Get-RequiredUnityVersion
    $tried = New-Object System.Collections.Generic.List[string]
    $others = New-Object System.Collections.Generic.List[string]

    $localFile = Join-Path $ProjectRoot 'global.local.txt'
    if (Test-Path -LiteralPath $localFile) {
        $configured = Read-UnityPathSetting -Path $localFile
        if (-not [string]::IsNullOrWhiteSpace($configured)) {
            [void]$tried.Add("global.local.txt  $configured")
            if (Test-Path -LiteralPath $configured) {
                $full = [System.IO.Path]::GetFullPath($configured)
                $warn = $null
                if ($full -notlike "*$version*") {
                    $warn = "This path does not contain $version. The project was saved with $version."
                }
                return New-UnityResult -Found $true -Path $full -Source 'global.local.txt' -Version $version -Warning $warn -Tried $tried -Others $others
            }
            return New-UnityResult -Found $false -Source 'global.local.txt' -Version $version -Reason 'global.local.txt sets UNITY_PATH, but that file does not exist. Global did not skip it and pick another editor.' -Tried $tried -Others $others
        }
        [void]$tried.Add('global.local.txt is present but UNITY_PATH is empty, so it was not used.')
    } else {
        [void]$tried.Add('global.local.txt  (not created; only needed when Unity is somewhere else)')
    }

    if (-not [string]::IsNullOrWhiteSpace($env:SIDNEY_UNITY)) {
        $envPath = $env:SIDNEY_UNITY.Trim().Trim('"')
        [void]$tried.Add("SIDNEY_UNITY  $envPath")
        if (Test-Path -LiteralPath $envPath) {
            $full = [System.IO.Path]::GetFullPath($envPath)
            $warn = $null
            if ($full -notlike "*$version*") {
                $warn = "SIDNEY_UNITY does not contain $version. The project was saved with $version."
            }
            return New-UnityResult -Found $true -Path $full -Source 'SIDNEY_UNITY environment variable' -Version $version -Warning $warn -Tried $tried -Others $others
        }
        return New-UnityResult -Found $false -Source 'SIDNEY_UNITY' -Version $version -Reason 'SIDNEY_UNITY is set, but that Unity.exe does not exist. Global did not ignore it and pick a different editor.' -Tried $tried -Others $others
    }

    $portable = [System.IO.Path]::GetFullPath((Join-Path $ProjectRoot '..\Toolchain\UnityPortable\Editor\Unity.exe'))
    [void]$tried.Add("toolchain  $portable")
    if (Test-Path -LiteralPath $portable) {
        return New-UnityResult -Found $true -Path $portable -Source 'toolchain folder beside this repo' -Version $version -Tried $tried -Others $others
    }

    foreach ($root in (Get-HubEditorRoots)) {
        if (-not (Test-Path -LiteralPath $root)) {
            [void]$tried.Add("Unity Hub  $root  (folder not there)")
            continue
        }
        $exact = $null
        foreach ($dir in @(Get-ChildItem -LiteralPath $root -Directory -ErrorAction SilentlyContinue)) {
            $candidate = Join-Path $dir.FullName 'Editor\Unity.exe'
            if ($dir.Name -eq $version) {
                $exact = $candidate
            } else {
                [void]$others.Add($candidate)
            }
        }
        if ($exact) {
            [void]$tried.Add("Unity Hub  $exact")
            if (Test-Path -LiteralPath $exact) {
                return New-UnityResult -Found $true -Path ([System.IO.Path]::GetFullPath($exact)) -Source "Unity Hub $version" -Version $version -Tried $tried -Others $others
            }
        } else {
            [void]$tried.Add("Unity Hub  $root  (no $version folder)")
        }
    }

    return New-UnityResult -Found $false -Source 'search' -Version $version -Reason "Unity $version was not found on this PC." -Tried $tried -Others $others
}

function Show-UnityChoice($Unity) {
    if ($Unity.Found) {
        Write-Host "  Unity     found  $($Unity.Version)" -ForegroundColor Green
        Write-Host "            $($Unity.Path)"
        Write-Host "            source: $($Unity.Source)"
        if ($Unity.Warning) {
            Write-Host "            $($Unity.Warning)" -ForegroundColor Yellow
        }
    } else {
        Write-Host "  Unity     NOT FOUND  ($($Unity.Version) is required)" -ForegroundColor Red
        if ($Unity.Reason) {
            Write-Host "            $($Unity.Reason)" -ForegroundColor Red
        }
    }
}

function Show-UnityMissingHelp($Unity) {
    Write-Host ''
    Write-Host '  Where Global looked:'
    foreach ($line in $Unity.Tried) {
        Write-Host "    $line"
    }
    if ($Unity.Others.Count -gt 0) {
        Write-Host ''
        Write-Host "  Other Unity Hub editors are installed, but this project wants $($Unity.Version):"
        foreach ($line in $Unity.Others) {
            Write-Host "    $line"
        }
    }
    Write-Trouble @(
        'Give global fix.txt to Codex on this computer.',
        'Codex should find Unity and write global.local.txt (UNITY_PATH=...).',
        'That file is gitignored. Do not commit it, and do not hardcode a',
        'personal drive letter into Global.cmd.',
        'The Windows build still belongs only in this folder''s Builds\Windows.'
    )
}

function Invoke-GitRead {
    param([Parameter(Mandatory = $true)][string[]]$GitArgs)
    if (-not (Get-Command git -ErrorAction SilentlyContinue)) {
        return [pscustomobject]@{ Ok = $false; Code = 127; Lines = @('git is not installed or not on PATH.') }
    }
    $prev = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $lines = @(& git -C $ProjectRoot @GitArgs 2>&1 | ForEach-Object { "$_" })
        $code = $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $prev
    }
    if ($null -eq $code) { $code = 1 }
    [pscustomobject]@{
        Ok    = ($code -eq 0)
        Code  = $code
        Lines = @($lines | Where-Object { $_ -ne $null })
    }
}

function Get-GitSnapshot {
    $snap = [ordered]@{
        GitInstalled = [bool](Get-Command git -ErrorAction SilentlyContinue)
        IsRepo       = $false
        Branch       = ''
        Commit       = ''
        StatusLine   = ''
        Dirty        = $false
        Files        = @()
    }
    if (-not $snap.GitInstalled) { return [pscustomobject]$snap }

    $inside = Invoke-GitRead -GitArgs @('rev-parse', '--is-inside-work-tree')
    $insideText = ($inside.Lines -join '').Trim()
    if (-not $inside.Ok -or $insideText -ne 'true') { return [pscustomobject]$snap }
    $snap.IsRepo = $true

    $branch = Invoke-GitRead -GitArgs @('branch', '--show-current')
    if ($branch.Ok) { $snap.Branch = ($branch.Lines -join '').Trim() }
    if (-not $snap.Branch) { $snap.Branch = '(detached HEAD)' }

    $commit = Invoke-GitRead -GitArgs @('rev-parse', '--short', 'HEAD')
    if ($commit.Ok) { $snap.Commit = ($commit.Lines -join '').Trim() }

    $sb = Invoke-GitRead -GitArgs @('status', '-sb')
    if ($sb.Ok -and $sb.Lines.Count -gt 0) { $snap.StatusLine = $sb.Lines[0] }

    $por = Invoke-GitRead -GitArgs @('status', '--porcelain')
    if ($por.Ok) {
        $snap.Files = @($por.Lines | Where-Object { -not [string]::IsNullOrWhiteSpace($_) })
        $snap.Dirty = ($snap.Files.Count -gt 0)
    } else {
        $snap.Dirty = $true
        $snap.Files = @('git status failed. Treat the tree as not safe to update.')
    }
    [pscustomobject]$snap
}

function Show-FileList([string[]]$Files) {
    $shown = 0
    foreach ($file in $Files) {
        if ($shown -ge 12) { break }
        Write-Host "    $file"
        $shown++
    }
    if ($Files.Count -gt 12) {
        Write-Host ("    ... {0} more" -f ($Files.Count - 12))
    }
}

function Show-DirtyHelp($Git) {
    Write-Host ''
    Write-Host '  UNCOMMITTED WORK' -ForegroundColor Yellow
    Write-Host '  Global did not change these files.' -ForegroundColor Yellow
    Show-FileList $Git.Files
    Write-Trouble @(
        'Update and Automatic stop so a pull cannot mix with your edits.',
        'Manual option 4 builds this working tree into Builds\Windows on this PC.',
        'That option does not switch branch, pull, or upload the build.',
        '',
        'Global will not stash, reset, restore, clean, commit, or discard files.',
        'Commit them yourself, or set them aside in git, then run Update again.',
        'Or leave them as they are and use Build this working tree.'
    )
}

function Get-EditorLockState {
    $lock = Join-Path $ProjectRoot 'Temp\UnityLockfile'
    $procs = @(Get-Process -Name 'Unity' -ErrorAction SilentlyContinue)
    $lockExists = Test-Path -LiteralPath $lock
    [pscustomobject]@{
        LockPath     = $lock
        LockExists   = $lockExists
        UnityRunning = ($procs.Count -gt 0)
        Blocking     = ($lockExists -and $procs.Count -gt 0)
    }
}

function Show-ProjectUnityProcesses {
    $procs = @(Get-CimInstance Win32_Process -Filter "Name='Unity.exe'" -ErrorAction SilentlyContinue)
    foreach ($p in $procs) {
        $cmd = [string]$p.CommandLine
        $kind = if ($cmd -match '-batchmode') { 'hidden batch run' } else { 'editor window' }
        $what = ''
        if ($cmd -match '-executeMethod\s+(\S+)') { $what = " $($Matches[1])" }
        $logArg = ''
        if ($cmd -match '-logFile\s+"([^"]+)"') { $logArg = "  log: $($Matches[1])" }
        Write-Host "    Unity PID $($p.ProcessId) ($kind$what) started $($p.CreationDate)$logArg" -ForegroundColor Yellow
    }
}

function Get-RunningLocalGame {
    $dir = Join-Path $ProjectRoot 'Builds\Windows'
    @(Get-Process -Name 'SidneyHarbor' -ErrorAction SilentlyContinue | Where-Object {
        $_.Path -and $_.Path.StartsWith($dir, [System.StringComparison]::OrdinalIgnoreCase)
    })
}

function Show-UnityOpenHelp($Lock) {
    Write-Trouble @(
        'Unity has this project open (Unity.exe is running and Temp\UnityLockfile exists).',
        'Global did not close it. Unsaved editor work is still in Unity.',
        '',
        'Manual option 2 closes Unity.',
        'Use it only when you can lose unsaved editor changes, then run this step again.',
        "Lock file: $($Lock.LockPath)"
    )
}

function Get-BuildIgnoreText($Git) {
    if (-not $Git.GitInstalled) {
        return 'Git is not on PATH. The build is still only in this folder. Global will not copy it.'
    }
    if (-not $Git.IsRepo) {
        return 'This folder is not a git repo. The build is still only in this folder.'
    }
    $ignored = Invoke-GitRead -GitArgs @('check-ignore', '-q', '--', 'Builds/Windows/SidneyHarbor.exe')
    if ($ignored.Ok) {
        return 'Git ignores Builds/. The exe stays on this PC. Global will not git-add it.'
    }
    return 'WARNING: Builds\Windows is not gitignored. Do not commit the exe. Global did not git-add it.'
}

function Test-UnderProject([string]$Path) {
    $root = [System.IO.Path]::GetFullPath($ProjectRoot).TrimEnd('\') + '\'
    $full = [System.IO.Path]::GetFullPath($Path)
    return $full.StartsWith($root, [System.StringComparison]::OrdinalIgnoreCase)
}

function Show-Status {
    Write-Head 'HARBOUR STATUS'
    Write-Host "  Project   $ProjectRoot"
    $unity = Resolve-UnityEditor
    Show-UnityChoice $unity

    $lock = Get-EditorLockState
    if ($lock.Blocking) {
        Write-Host '  Editor    OPEN on this project' -ForegroundColor Yellow
        Write-Host '            Close it from Manual option 2 before Update or Build.'
    } elseif ($lock.UnityRunning) {
        Write-Host '  Editor    Unity.exe is running. This project has no lock file.' -ForegroundColor Yellow
    } elseif ($lock.LockExists) {
        Write-Host '  Editor    Unity is closed, but a stale lock file remains.' -ForegroundColor Yellow
        Write-Host '            Update clears a stale lock. This screen does not delete it.'
    } else {
        Write-Host '  Editor    closed' -ForegroundColor Green
    }

    $git = Get-GitSnapshot
    if (-not $git.GitInstalled) {
        Write-Host '  Git       git is not on PATH' -ForegroundColor Yellow
    } elseif (-not $git.IsRepo) {
        Write-Host '  Git       this folder is not a git working tree' -ForegroundColor Yellow
    } else {
        $dirtyText = if ($git.Dirty) { "$($git.Files.Count) uncommitted" } else { 'clean' }
        $color = if ($git.Dirty) { 'Yellow' } else { 'Green' }
        Write-Host "  Git       $($git.Branch)  $($git.Commit)  $dirtyText" -ForegroundColor $color
        if ($git.StatusLine) { Write-Host "            $($git.StatusLine)" }
        Write-Host '            Ahead/behind is from the last fetch. This screen does not contact the server.'
        if ($git.Dirty) {
            Show-FileList $git.Files
            Write-Host '            Global will not stash, reset, or discard these.'
        }
    }

    $exe = Join-Path $ProjectRoot 'Builds\Windows\SidneyHarbor.exe'
    if (Test-Path -LiteralPath $exe) {
        $item = Get-Item -LiteralPath $exe
        $mb = [math]::Round($item.Length / 1MB, 1)
        Write-Host '  Local game  present' -ForegroundColor Green
        Write-Host "            $($item.FullName)"
        Write-Host "            $($item.LastWriteTime.ToString('yyyy-MM-dd HH:mm'))   $mb MB"
    } else {
        Write-Host '  Local game  not built yet' -ForegroundColor Yellow
        Write-Host "            $exe"
    }
    Write-Host "            $(Get-BuildIgnoreText $git)"

    $info = Join-Path $ProjectRoot 'Builds\Windows\build-info.txt'
    if (Test-Path -LiteralPath $info) {
        Write-Host '  Last build stamp (the exe on disk, not a branch change)'
        Get-Content -LiteralPath $info | ForEach-Object { Write-Host "            $_" }
    }

    Write-Host ''
    Write-Host '  Status only. No files were changed.' -ForegroundColor DarkGray
}

function Show-Paths {
    Write-Head 'UNITY PATHS'
    $unity = Resolve-UnityEditor
    Show-UnityChoice $unity
    Write-Host ''
    Write-Host '  Search order. A personal path that is set and wrong stops the search.'
    foreach ($line in $unity.Tried) {
        Write-Host "    $line"
    }
    if ($unity.Others.Count -gt 0) {
        Write-Host ''
        Write-Host "  Other Hub editors were seen and not used (this project wants $($unity.Version)):"
        foreach ($line in $unity.Others) {
            Write-Host "    $line"
        }
    }
    Write-Host ''
    Write-Host '  For this PC only, create global.local.txt next to Global.cmd:'
    Write-Host ''
    Write-Host '    UNITY_PATH=C:\Path\To\Editor\Unity.exe'
    Write-Host ''
    Write-Host '  *.local.txt is gitignored. Do not commit that file.'
    Write-Host '  Do not paste a personal drive letter into Global.cmd.'
    Write-Host '  Menu option 8 prints the Codex prompt (global fix.txt).'
    Write-Host '  Builds still go only to Builds\Windows inside this folder.'
}

function Show-Note {
    Write-Head 'CODEX PATH NOTE'
    Write-Host '  This prints global fix.txt. Reading it changes nothing.'
    Write-Host '  Hand that file to Codex when Unity lives somewhere else on a PC.'
    Write-Host ''
    $note = Join-Path $ProjectRoot 'global fix.txt'
    if (-not (Test-Path -LiteralPath $note)) {
        Write-Host '  global fix.txt is missing from the project folder.' -ForegroundColor Red
        return 1
    }
    Write-Rule
    Get-Content -LiteralPath $note | ForEach-Object { Write-Host $_ }
    Write-Rule
    return 0
}

function Invoke-TeamUpdate([string]$UnityPath) {
    $update = Join-Path $PSScriptRoot 'update.ps1'
    if (-not (Test-Path -LiteralPath $update)) {
        Write-Host '  Tools\update.ps1 is missing, so Global cannot update.' -ForegroundColor Red
        return 1
    }
    Write-Host '  Running Tools\update.ps1.'
    Write-Host '  It may check out SidneyHarbourMain and fast-forward.'
    Write-Host '  It will not merge, rebase, reset, or stash.'
    Write-Host '  If a rebuild runs, Library\PlayerDataCache is deleted first.'
    Write-Host '  That cache makes Unity reuse the old packed town.'
    Write-Host '  Any new exe stays in this clone: Builds\Windows\SidneyHarbor.exe'
    Write-Host ''
    # Out-Host prints the updater without turning its log into this function's return value.
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $update -UnityPath $UnityPath -FullPlayer | Out-Host
    if ($null -eq $LASTEXITCODE) { return 1 }
    return [int]$LASTEXITCODE
}

function Show-UpdateFailedHelp {
    Write-Trouble @(
        'The updater stopped. Global did not try to repair git.',
        'Your files were not stashed, reset, merged, rebased, or discarded by Global.',
        '',
        'Typical causes, which need a person:',
        '  - SidneyHarbourMain and origin have diverged (do not reset to "fix" it).',
        '  - The network, or git login, failed.',
        '  - Unity failed the player build. See LocalToolData\Update\player.log.',
        '  - Unity still has this project open.',
        '',
        'The updater may already have switched the branch to SidneyHarbourMain',
        'before a later step failed. Global will not switch the branch back.',
        'The local exe, if one already existed, is still the previous build',
        'until a build prints that it succeeded.'
    )
}

function Invoke-UpdateAction {
    Write-Head 'UPDATE SIDNEYHARBOURMAIN'
    Write-Host '  Fast-forward SidneyHarbourMain. This step does not open the game.'
    Write-Host '  A rebuild, when one is needed, stays in this folder''s Builds\Windows.'
    $unity = Resolve-UnityEditor
    Show-UnityChoice $unity
    if (-not $unity.Found) {
        Show-UnityMissingHelp $unity
        return 1
    }
    $lock = Get-EditorLockState
    if ($lock.Blocking) {
        Show-UnityOpenHelp $lock
        return 1
    }
    if ($lock.LockExists -and -not $lock.UnityRunning) {
        Write-Host '  A stale lock file is present. The updater clears it when Unity is closed.'
    }
    $git = Get-GitSnapshot
    if (-not $git.GitInstalled) {
        Write-Trouble @('Git is not on PATH, so this cannot update SidneyHarbourMain.')
        return 1
    }
    if (-not $git.IsRepo) {
        Write-Trouble @('This folder is not a git working tree, so there is nothing to fast-forward.', 'Manual option 4 can still build the Unity project that is here.')
        return 1
    }
    Write-Host "  Branch    $($git.Branch)  $($git.Commit)"
    if ($git.StatusLine) { Write-Host "  $($git.StatusLine)" }
    if ($git.Dirty) {
        Show-DirtyHelp $git
        return 1
    }
    Write-Host '  Working tree is clean. Ahead/behind was not refreshed; the updater will fetch.'
    Write-Host ''
    $code = Invoke-TeamUpdate -UnityPath $unity.Path
    if ($code -ne 0) {
        Show-UpdateFailedHelp
        return $code
    }
    Write-Host ''
    Write-Host '  Update finished. The game was not opened.' -ForegroundColor Green
    Write-Host '  Manual option 5 plays Builds\Windows\SidneyHarbor.exe from this folder.'
    return 0
}

function Write-BuildStamp($Git) {
    $dir = Join-Path $ProjectRoot 'Builds\Windows'
    if (-not (Test-UnderProject $dir)) { return }
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
    $branch = 'unversioned'
    $commit = 'unknown'
    $dirty = '0'
    if ($Git.IsRepo) {
        if ($Git.Branch) { $branch = $Git.Branch }
        if ($Git.Commit) { $commit = $Git.Commit }
        if ($Git.Dirty) { $dirty = '1' }
    }
    @(
        "branch=$branch"
        "commit=$commit"
        "dirty=$dirty"
        "built=$((Get-Date).ToString('o'))"
        'local=1'
        'output=Builds/Windows/SidneyHarbor.exe'
    ) | Set-Content -LiteralPath (Join-Path $dir 'build-info.txt') -Encoding ascii
}

function Clear-PlayerDataCache {
    $cache = Join-Path $ProjectRoot 'Library\PlayerDataCache'
    if (-not (Test-UnderProject $cache)) {
        Write-Host '  Refusing to delete a player cache outside this project.' -ForegroundColor Red
        return $false
    }
    if (-not (Test-Path -LiteralPath $cache)) {
        Write-Host '  Library\PlayerDataCache is not there. Unity will pack a fresh player.'
        return $true
    }
    Write-Host '  Deleting Library\PlayerDataCache so Unity repacks the scene, not scripts only.'
    Remove-Item -LiteralPath $cache -Recurse -Force -ErrorAction SilentlyContinue
    if (Test-Path -LiteralPath $cache) {
        Write-Host '  Could not delete Library\PlayerDataCache. Close Unity and run this again.' -ForegroundColor Red
        return $false
    }
    Write-Host '  The exe date can stay old. New content lands in SidneyHarbor_Data.'
    return $true
}

function Show-LogTail([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path)) { return }
    Write-Host '  Last lines of the Unity log:'
    Get-Content -LiteralPath $Path -Tail 20 | ForEach-Object { Write-Host "    $_" }
}

function Invoke-BuildLocal {
    Write-Head 'BUILD THIS WORKING TREE'
    Write-Host '  Packages the files on disk now, including uncommitted work.'
    Write-Host '  Does not fetch, pull, checkout, switch branch, or commit.'
    $dest = Join-Path $ProjectRoot 'Builds\Windows\SidneyHarbor.exe'
    if (-not (Test-UnderProject $dest)) {
        Write-Host '  Refusing to build: the output path is outside this project.' -ForegroundColor Red
        return 1
    }
    Write-Host "  Output    $dest"
    Write-Host '  Nothing is copied to a shared folder, a network drop, or another clone.'

    $unity = Resolve-UnityEditor
    Show-UnityChoice $unity
    if (-not $unity.Found) {
        Show-UnityMissingHelp $unity
        return 1
    }
    $lock = Get-EditorLockState
    if ($lock.Blocking) {
        Show-UnityOpenHelp $lock
        return 1
    }

    $git = Get-GitSnapshot
    if ($git.IsRepo -and $git.Dirty) {
        Write-Host '  Uncommitted files are included in the local build. They are not committed.'
        Show-FileList $git.Files
    } elseif ($git.IsRepo) {
        Write-Host "  Clean tree on $($git.Branch) $($git.Commit). No branch switch."
    } else {
        Write-Host '  Building the project as it sits on disk. Git will not be modified.'
    }

    return [int](Invoke-TrackedPlayerBuild -Git $git -UnityPath $unity.Path -NextStep 'Manual option 5 plays this exe. It was not copied anywhere.')
}

function Invoke-TrackedPlayerBuild {
    param(
        $Git,
        [string]$UnityPath,
        [string]$NextStep
    )
    $dest = Join-Path $ProjectRoot 'Builds\Windows\SidneyHarbor.exe'
    if (-not (Test-UnderProject $dest)) {
        Write-Host '  Refusing to build: the output path is outside this project.' -ForegroundColor Red
        return 1
    }
    $runner = Join-Path $PSScriptRoot 'run_unity_on_d.ps1'
    if (-not (Test-Path -LiteralPath $runner)) {
        Write-Host '  Tools\run_unity_on_d.ps1 is missing, so Global cannot build.' -ForegroundColor Red
        return 1
    }

    # Re-check right before launching: another build (a script, an agent, a teammate's
    # tool) can open the project between the menu's first check and this point.
    $lock = Get-EditorLockState
    if ($lock.Blocking) {
        Show-UnityOpenHelp $lock
        Show-ProjectUnityProcesses
        return 1
    }
    $games = @(Get-RunningLocalGame)
    if ($games.Count -gt 0) {
        Write-Trouble @(
            'SidneyHarbor.exe from this folder is still running, so Unity cannot replace it.',
            "Close the game window(s) and run this step again. PIDs: $(($games | ForEach-Object { $_.Id }) -join ', ')"
        )
        return 1
    }

    Write-Host ''
    if (-not (Clear-PlayerDataCache)) { return 1 }
    Write-Host '  Unity runs hidden. A full player build often takes several minutes.'
    Write-Host '  The next line is the build phase. It is not a percent of time remaining.'
    Write-Host '  Unity may rewrite Reports\Sidney\player-build.txt. Global will not revert it.'
    $log = Join-Path $ProjectRoot 'LocalToolData\Global\player.log'
    $started = Get-Date
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $runner `
        -Method 'SidneyHarbor.EditorTools.SidneyGameBuilder.PlayerOnly' `
        -LowMemory -ForceFullPlayer `
        -LogDir 'LocalToolData/Global' -LogName 'player.log' `
        -UnityPath $UnityPath -ShowProgress | Out-Host
    if ($null -eq $LASTEXITCODE) { $code = 1 } else { $code = [int]$LASTEXITCODE }

    $reportPath = Join-Path $ProjectRoot 'Reports\Sidney\player-build.txt'
    $reportText = ''
    if (Test-Path -LiteralPath $reportPath) {
        $reportText = Get-Content -LiteralPath $reportPath -Raw
    }
    $reportFresh = (Test-Path -LiteralPath $reportPath) -and ((Get-Item -LiteralPath $reportPath).LastWriteTime -ge $started.AddSeconds(-30))
    $built = ($code -eq 0) -and $reportFresh -and ($reportText -match 'player build: Succeeded') -and ($reportText -match '(?m)^OK\s*$')
    $exeReady = (Test-Path -LiteralPath $dest) -and (Test-UnderProject $dest)

    if (-not $built -or -not $exeReady) {
        Write-Host ''
        Write-Host "  Build failed (Unity exit $code)." -ForegroundColor Red
        if ($reportText -and $reportFresh) {
            Write-Host $reportText
        } elseif ($reportText) {
            Write-Host '  (Reports\Sidney\player-build.txt is from an earlier build, so it is not shown.)'
        }
        Show-LogTail $log
        $lockNow = Get-EditorLockState
        if ($lockNow.Blocking) {
            Write-Host ''
            Write-Host '  Another Unity has this project open, so this build quit right away.' -ForegroundColor Yellow
            Show-ProjectUnityProcesses
            Write-Host '  Wait for it to finish (or close it), then run this step again.' -ForegroundColor Yellow
        }
        Write-Trouble @(
            'The local game was not replaced with a build from anywhere else.',
            'If an older SidneyHarbor.exe is still in Builds\Windows, Play opens that one.',
            "Log: $log"
        )
        return 1
    }

    Write-BuildStamp $Git
    Write-Host ''
    Write-Host '  Local build is ready.' -ForegroundColor Green
    Write-Host "  $dest"
    Write-Host '  If the exe date looks old, open SidneyHarbor_Data. That folder holds the packed town.'
    if ((Test-Path -LiteralPath $log) -and (Select-String -LiteralPath $log -Pattern 'Run script only build' -Quiet)) {
        Write-Host '  Unity still reported a scripts-only player. The packed town may be the previous one.' -ForegroundColor Yellow
    }
    Write-Host "  $(Get-BuildIgnoreText $Git)" -ForegroundColor Green
    $after = Get-GitSnapshot
    if ($after.IsRepo -and $after.Dirty) {
        Write-Host ''
        Write-Host '  Git now shows changes. Global left them alone:' -ForegroundColor Yellow
        Show-FileList $after.Files
        Write-Host '  If the next Update stops, commit or set those files aside yourself.'
    }
    if ($NextStep) { Write-Host "  $NextStep" }
    return 0
}

function Get-OriginBranchNames {
    # Only names that exist on origin after fetch --prune. Leftover local branches stay on disk and are not listed.
    $names = New-Object System.Collections.Generic.List[string]
    $seen = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
    $remote = Invoke-GitRead -GitArgs @('for-each-ref', '--format=%(refname:short)', 'refs/remotes/origin')
    if (-not $remote.Ok) { return @() }
    foreach ($line in $remote.Lines) {
        $name = "$line".Trim()
        if ([string]::IsNullOrWhiteSpace($name)) { continue }
        if ($name -eq 'origin' -or $name -eq 'origin/HEAD' -or $name -eq 'HEAD') { continue }
        if (-not $name.StartsWith('origin/')) { continue }
        $name = $name.Substring(7)
        if ([string]::IsNullOrWhiteSpace($name) -or $name -eq 'HEAD') { continue }
        if ($seen.Add($name)) { [void]$names.Add($name) }
    }
    $names.Sort([StringComparer]::OrdinalIgnoreCase)
    return @($names)
}

function Test-GitRef([string]$Ref) {
    $check = Invoke-GitRead -GitArgs @('show-ref', '--verify', '--quiet', $Ref)
    return [bool]$check.Ok
}

function Switch-ToOriginBranch([string]$Name) {
    if (-not (Test-GitRef "refs/remotes/origin/$Name")) {
        Write-Trouble @("origin/$Name is not on the updated list. Nothing was switched or built.")
        return $false
    }
    if (Test-GitRef "refs/heads/$Name") {
        Write-Host "  Checking out $Name..."
        $checkout = Invoke-GitRead -GitArgs @('checkout', $Name)
    } else {
        Write-Host "  Checking out $Name from origin..."
        $checkout = Invoke-GitRead -GitArgs @('checkout', '--track', "origin/$Name")
    }
    foreach ($line in $checkout.Lines) {
        if (-not [string]::IsNullOrWhiteSpace($line)) { Write-Host "  $line" }
    }
    if (-not $checkout.Ok) {
        Write-Trouble @('Checkout stopped. Global did not stash, reset, or merge.', 'This branch was not built.')
        return $false
    }
    Write-Host "  Fast-forwarding $Name from origin..."
    $pull = Invoke-GitRead -GitArgs @('pull', '--ff-only', 'origin', $Name)
    foreach ($line in $pull.Lines) {
        if (-not [string]::IsNullOrWhiteSpace($line)) { Write-Host "  $line" }
    }
    if (-not $pull.Ok) {
        Write-Trouble @(
            "Could not fast-forward $Name. Global did not merge or reset, and it was not built.",
            'This PC and origin have diverged, or the pull could not finish.',
            'If checkout already moved onto that branch, Global will not switch it back.',
            'Set local commits aside yourself, then press B again.'
        )
        return $false
    }
    $head = Invoke-GitRead -GitArgs @('rev-parse', 'HEAD')
    $tip = Invoke-GitRead -GitArgs @('rev-parse', "origin/$Name")
    $headText = if ($head.Ok) { ($head.Lines -join '').Trim() } else { '' }
    $tipText = if ($tip.Ok) { ($tip.Lines -join '').Trim() } else { '' }
    if ($headText -and $tipText -and $headText -ne $tipText) {
        Write-Host "  This PC is ahead of origin/$Name. The build includes those local commits. Global did not reset." -ForegroundColor Yellow
    }
    return $true
}

function Test-LocalBuildMatches($Git) {
    if (-not $Git.IsRepo -or $Git.Dirty -or -not $Git.Commit) { return $false }
    $info = Join-Path $ProjectRoot 'Builds\Windows\build-info.txt'
    $exe = Join-Path $ProjectRoot 'Builds\Windows\SidneyHarbor.exe'
    $data = Join-Path $ProjectRoot 'Builds\Windows\SidneyHarbor_Data'
    if (-not (Test-Path -LiteralPath $info) -or -not (Test-Path -LiteralPath $exe) -or -not (Test-Path -LiteralPath $data)) { return $false }
    $stamp = @{}
    Get-Content -LiteralPath $info | ForEach-Object {
        $pair = $_.Split('=', 2)
        if ($pair.Length -eq 2) { $stamp[$pair[0]] = $pair[1] }
    }
    return ($stamp['branch'] -eq $Git.Branch -and $stamp['commit'] -eq $Git.Commit -and $stamp['dirty'] -eq '0')
}

function Invoke-BuildBranch {
    Write-Head 'BUILD A BRANCH'
    Write-Host '  Global updates origin first, then lists only branches that exist there now.'
    Write-Host '  Pick any teammate''s current branch. It is checked out, fast-forwarded,'
    Write-Host '  built into this folder''s Builds\Windows, and opened. Nothing is uploaded.'
    Write-Host '  Enter builds the files on disk now, including uncommitted work, and does not switch.'
    Write-Host '  Another branch stops if those files are still uncommitted.'
    Write-Host '  Branches saved only on this PC stay hidden. They are not deleted.'
    $unity = Resolve-UnityEditor
    Show-UnityChoice $unity
    if (-not $unity.Found) {
        Show-UnityMissingHelp $unity
        return 1
    }
    $lock = Get-EditorLockState
    if ($lock.Blocking) {
        Show-UnityOpenHelp $lock
        return 1
    }
    $git = Get-GitSnapshot
    if (-not $git.GitInstalled -or -not $git.IsRepo) {
        Write-Trouble @('This folder is not a git working tree, so there is no branch list.', 'Manual option 4 can still build the project that is here.')
        return 1
    }

    Write-Host ''
    Write-Host '  Updating from origin before the list. Deleted branches will not be shown.'
    # Command-line refspec so a single-branch clone still receives every teammate's branch.
    # --prune drops remote-tracking names origin has deleted. Local branches are left in place.
    $fetch = Invoke-GitRead -GitArgs @('fetch', '--prune', 'origin', '+refs/heads/*:refs/remotes/origin/*')
    foreach ($line in $fetch.Lines) {
        if (-not [string]::IsNullOrWhiteSpace($line)) { Write-Host "  $line" }
    }
    if (-not $fetch.Ok) {
        Write-Trouble @(
            'The branch list was not shown, because origin could not be updated.',
            'Global will not offer branches saved only on this PC.',
            'Check the network or git login, then press B again.',
            'Manual option 4 can still build the files already on disk.'
        )
        return 1
    }
    $names = @(Get-OriginBranchNames)
    if ($names.Count -eq 0) {
        Write-Trouble @('Origin has no branches after the update. Nothing was switched or built.')
        return 1
    }
    Write-Host ''
    Write-Host "  You are on: $($git.Branch)  $($git.Commit)"
    if ($git.Dirty) {
        Write-Host "  Uncommitted files: $($git.Files.Count). Enter builds them here. A branch number stops."
    } else {
        Write-Host '  Working tree is clean.'
    }
    $listed = $false
    foreach ($name in $names) {
        if ($name -eq $git.Branch) { $listed = $true }
    }
    if (-not $listed -and $git.Branch -and $git.Branch -ne '(detached HEAD)') {
        Write-Host "  $($git.Branch) is not on origin, so it is not listed. Enter still builds the files on disk."
    }
    Write-Host ''
    Write-Host '  [Enter]  Build this working tree (no branch switch, no pull)'
    for ($i = 0; $i -lt $names.Count; $i++) {
        $mark = if ($names[$i] -eq $git.Branch) { '  (current)' } else { '' }
        Write-Host ("  {0,2}) {1}{2}" -f ($i + 1), $names[$i], $mark)
    }
    Write-Host ''
    $choice = Read-Host '  Branch number, or Enter for this working tree'
    $buildAsIs = $false
    if ([string]::IsNullOrWhiteSpace($choice)) {
        $buildAsIs = $true
    } else {
        $n = 0
        if (-not [int]::TryParse($choice.Trim(), [ref]$n) -or $n -lt 1 -or $n -gt $names.Count) {
            Write-Trouble @('That was not a number from the list. Nothing was switched or built.')
            return 1
        }
        $target = $names[$n - 1]
        $alreadyHere = ($target -eq $git.Branch)
        if (-not $alreadyHere -and $git.Dirty) {
            Show-DirtyHelp $git
            Write-Host '  Enter at this list builds this working tree without switching.'
            return 1
        }
        if ($alreadyHere -and $git.Dirty) {
            $buildAsIs = $true
        } else {
            if (-not (Switch-ToOriginBranch $target)) { return 1 }
            $git = Get-GitSnapshot
        }
    }

    if (Test-LocalBuildMatches $git) {
        Write-Host "  This PC already has a local build of $($git.Branch) at $($git.Commit)." -ForegroundColor Green
        Write-Host '  Opening that exe. Delete Builds\Windows\build-info.txt and run B again to rebuild.'
        return [int](Start-LocalGame)
    }
    if ($buildAsIs) {
        Write-Host "  Building the files on disk now ($($git.Branch)). No branch switch."
    }

    $code = [int](Invoke-TrackedPlayerBuild -Git $git -UnityPath $unity.Path -NextStep 'Opening this local build.')
    if ($code -ne 0) { return $code }
    return [int](Start-LocalGame)
}

function Start-LocalGame {
    Write-Head 'PLAY LOCAL BUILD'
    $dir = Join-Path $ProjectRoot 'Builds\Windows'
    $exe = Join-Path $dir 'SidneyHarbor.exe'
    $data = Join-Path $dir 'SidneyHarbor_Data'
    if (-not (Test-UnderProject $exe)) {
        Write-Host '  Refusing to start a game from outside this project.' -ForegroundColor Red
        return 1
    }
    if (-not (Test-Path -LiteralPath $exe)) {
        Write-Trouble @(
            'There is no local Windows build yet.',
            "Expected: $exe",
            'Run Automatic, or Manual option 3 (update), 4 (this working tree), or B (a branch).',
            'Global does not search other folders or another person''s build.'
        )
        return 1
    }
    if (-not (Test-Path -LiteralPath $data)) {
        Write-Trouble @(
            'SidneyHarbor.exe is here, but SidneyHarbor_Data is missing.',
            'The local build did not finish. Build again.',
            'Global did not copy a replacement from another machine.'
        )
        return 1
    }

    $logs = Join-Path $ProjectRoot 'LocalToolData\PlayerLogs'
    $temp = Join-Path $ProjectRoot 'LocalToolData\PlayerTemp'
    New-Item -ItemType Directory -Force -Path $logs, $temp | Out-Null
    $oldTemp = $env:TEMP
    $oldTmp = $env:TMP
    try {
        $env:TEMP = $temp
        $env:TMP = $temp
        $proc = Start-Process -FilePath $exe -WorkingDirectory $ProjectRoot -PassThru -ArgumentList @(
            '-logFile', (Join-Path $logs 'player.log'),
            '-crash-report-folder', $logs
        )
    } finally {
        if ($null -ne $oldTemp) { $env:TEMP = $oldTemp }
        if ($null -ne $oldTmp) { $env:TMP = $oldTmp }
    }
    if (-not $proc) {
        Write-Host '  Windows did not start the local game.' -ForegroundColor Red
        return 1
    }
    Write-Host "  Started the local game (process $($proc.Id))." -ForegroundColor Green
    Write-Host "  $exe"
    Write-Host "  Log: $(Join-Path $logs 'player.log')"
    return 0
}

function Invoke-OpenUnity {
    Write-Head 'OPEN IN UNITY'
    $unity = Resolve-UnityEditor
    Show-UnityChoice $unity
    if (-not $unity.Found) {
        Show-UnityMissingHelp $unity
        return 1
    }
    $lock = Get-EditorLockState
    if ($lock.Blocking) {
        Show-UnityOpenHelp $lock
        Write-Host '  A second editor was not started.'
        return 1
    }
    Start-Process -FilePath $unity.Path -WorkingDirectory $ProjectRoot -ArgumentList @(
        '--burst-disable-compilation',
        '-projectPath', $ProjectRoot
    ) | Out-Null
    Write-Host '  Unity is opening this project.' -ForegroundColor Green
    Write-Host "  $($unity.Path)"
    return 0
}

function Invoke-CloseUnity {
    if (-not $Confirm) {
        Write-Host '  Refusing to close Unity without -Confirm from the menu.' -ForegroundColor Yellow
        return 1
    }
    Write-Head 'CLOSING UNITY'
    Write-Host '  Git files are not part of this step.'
    $names = @(
        'Unity.exe',
        'Unity Hub.exe',
        'UnityCrashHandler64.exe',
        'UnityShaderCompiler.exe',
        'Unity.Licensing.Client.exe'
    )
    foreach ($name in $names) {
        $prev = $ErrorActionPreference
        $ErrorActionPreference = 'Continue'
        try {
            & taskkill.exe /F /T /IM $name *> $null
            $code = $LASTEXITCODE
        } finally {
            $ErrorActionPreference = $prev
        }
        if ($code -eq 0) {
            Write-Host "  Closed $name." -ForegroundColor Green
        } else {
            Write-Host "  $name was not running."
        }
    }
    Start-Sleep -Milliseconds 400
    $still = @(Get-Process -Name 'Unity' -ErrorAction SilentlyContinue)
    if ($still.Count -gt 0) {
        Write-Host '  Unity.exe is still running. Close it from the taskbar and try again.' -ForegroundColor Yellow
        return 1
    }
    Write-Host ''
    Write-Host '  Unity is closed.' -ForegroundColor Green
    Write-Host '  If Git is asking "Should I try again?", switch to that window and press y.'
    Write-Host '  If that prompt is already gone, run Update from this menu.'
    return 0
}

function Invoke-Automatic {
    Write-Head 'AUTOMATIC'
    Write-Host '  1. Find Unity and make sure this project is not open in the editor.'
    Write-Host '  2. Read git. Stop if an update would need a repair.'
    Write-Host '  3. Fast-forward SidneyHarbourMain. Rebuild locally only when the game is behind.'
    Write-Host '  4. If that finishes, open this folder''s SidneyHarbor.exe.'
    Write-Host ''

    Write-Host '  Step 1 of 4. Unity.' -ForegroundColor Cyan
    $unity = Resolve-UnityEditor
    Show-UnityChoice $unity
    if (-not $unity.Found) {
        Show-UnityMissingHelp $unity
        return 1
    }
    $lock = Get-EditorLockState
    if ($lock.Blocking) {
        Show-UnityOpenHelp $lock
        return 1
    }
    if ($lock.LockExists -and -not $lock.UnityRunning) {
        Write-Host '  Stale lock file found. The updater clears it because Unity is not running.'
    }

    Write-Host ''
    Write-Host '  Step 2 of 4. Git, read only.' -ForegroundColor Cyan
    $git = Get-GitSnapshot
    if (-not $git.GitInstalled) {
        Write-Trouble @('Git is not on PATH, so Automatic cannot update SidneyHarbourMain.', 'You can still use Manual option 4 if the Unity project is here.')
        return 1
    }
    if (-not $git.IsRepo) {
        Write-Trouble @('This folder is not a git working tree.', 'Automatic cannot update SidneyHarbourMain.', 'Manual option 4 can still build the project that is here.')
        return 1
    }
    Write-Host "  Branch    $($git.Branch)  $($git.Commit)"
    if ($git.StatusLine) { Write-Host "  $($git.StatusLine)" }
    if ($git.Dirty) {
        Show-DirtyHelp $git
        return 1
    }
    Write-Host '  Working tree is clean.'

    Write-Host ''
    Write-Host '  Step 3 of 4. Update, then a local rebuild if the game is out of date.' -ForegroundColor Cyan
    $code = Invoke-TeamUpdate -UnityPath $unity.Path
    if ($code -ne 0) {
        Show-UpdateFailedHelp
        return $code
    }

    Write-Host ''
    Write-Host '  Step 4 of 4. Open the local build.' -ForegroundColor Cyan
    return [int](Start-LocalGame)
}

try {
    $code = 0
    switch ($Action) {
        'Automatic'  { $code = Invoke-Automatic }
        'Status'     { Show-Status }
        'CloseUnity' { $code = Invoke-CloseUnity }
        'Update'     { $code = Invoke-UpdateAction }
        'BuildLocal' { $code = Invoke-BuildLocal }
        'BuildBranch'{ $code = Invoke-BuildBranch }
        'Play'       { $code = Start-LocalGame }
        'OpenUnity'  { $code = Invoke-OpenUnity }
        'Paths'      { Show-Paths }
        'Note'       { $code = Show-Note }
    }
    if ($null -eq $code) { $code = 0 }
    exit [int]$code
} catch {
    Write-Host ''
    Write-Host "  $($_.Exception.Message)" -ForegroundColor Red
    if ($_.InvocationInfo.ScriptLineNumber) {
        Write-Host "  (Tools\global.ps1 line $($_.InvocationInfo.ScriptLineNumber))" -ForegroundColor Red
    }
    Write-Host '  Global stopped. It did not stash, reset, merge, rebase, or discard files.' -ForegroundColor Yellow
    exit 1
}
