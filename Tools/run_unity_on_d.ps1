param(
    [string]$Method = '',          # empty = just open the project (import/compile) and quit
    [string]$LogName = 'unity-d-drive.log',
    [switch]$Graphics,
    [switch]$SkipPortrait,
    [switch]$LowMemory,
    [switch]$ForceFullPlayer,
    [string]$LogDir = 'Reports/Sidney/TexturedHero',
    [string]$UnityPath = '',
    [string[]]$ExtraArgs = @(),
    [switch]$ShowProgress,
    [switch]$NoQuit                # leave out -quit: the method keeps the editor running (Play Mode checks) and exits it itself
)
$ErrorActionPreference = 'Stop'

function Get-UnityLogTail {
    param([string]$Path, [datetime]$StartedAt, [int]$MaxLines = 40)
    $log = Get-Item -LiteralPath $Path -ErrorAction SilentlyContinue
    if (-not $log -or $log.LastWriteTimeUtc -lt $StartedAt) { return @() }
    $stream = $null
    try {
        $stream = [System.IO.File]::Open($Path, 'Open', 'Read', 'ReadWrite')
        $take = [Math]::Min([int64]$stream.Length, 65536)
        if ($take -le 0) { return @() }
        [void]$stream.Seek(-$take, 'End')
        $buf = New-Object byte[] $take
        [void]$stream.Read($buf, 0, $take)
        $text = [System.Text.Encoding]::UTF8.GetString($buf)
        return @($text -split "`r?`n" | Where-Object { -not [string]::IsNullOrWhiteSpace($_) } | Select-Object -Last $MaxLines)
    } catch {
        return @()
    } finally {
        if ($null -ne $stream) { $stream.Dispose() }
    }
}

function Get-BuildPhase {
    param([string[]]$Lines, [int]$Current = 1)
    $phase = [Math]::Max(1, $Current)
    $text = ($Lines -join "`n")
    if ($text -match '(?i)Asset Database|Start importing|Importing|Refreshing native') { $phase = [Math]::Max($phase, 2) }
    if ($text -match '(?i)script compilation|Compilation pipeline|MonoManager|Scripts have compiler') { $phase = [Math]::Max($phase, 3) }
    if ($text -match '(?i)BuildPlayer|Building Player|build player') { $phase = [Math]::Max($phase, 4) }
    if ($text -match '(?i)Building scene|Write data|SerializedFile|player build:') { $phase = [Math]::Max($phase, 5) }
    if ($phase -gt 5) { $phase = 5 }
    return $phase
}

function Wait-UnityWithProgress {
    param($Process, [string]$LogPath, [datetime]$StartedAt)
    $labels = @(
        'Starting Unity',
        'Importing assets',
        'Compiling scripts',
        'Building the player',
        'Writing the game'
    )
    $spin = @('|', '/', '-', '\')
    $tick = 0
    $phase = 1
    $width = 96
    $started = Get-Date
    while (-not $Process.HasExited) {
        $lines = @(Get-UnityLogTail -Path $LogPath -StartedAt $StartedAt)
        $phase = Get-BuildPhase -Lines $lines -Current $phase
        $last = 'waiting for the Unity log'
        if ($lines.Count -gt 0) {
            $last = ([string]$lines[-1] -replace '\s+', ' ').Trim()
        }
        $bar = ('#' * $phase) + ('-' * (5 - $phase))
        $elapsed = (Get-Date) - $started
        $clock = '{0:00}:{1:00}' -f [int][Math]::Floor($elapsed.TotalMinutes), $elapsed.Seconds
        $text = '  {0} {1} [{2}] {3} | {4}' -f $spin[$tick % 4], $clock, $bar, $labels[$phase - 1], $last
        if ($text.Length -gt $width) { $text = $text.Substring(0, $width) }
        Write-Host ("`r" + $text.PadRight($width)) -NoNewline
        $tick++
        Start-Sleep -Milliseconds 500
    }
    $Process.WaitForExit()
    Write-Host ''
}

function Show-PlayerWriteErrors {
    param([string]$LogPath, [datetime]$StartedAt)
    $log = Get-Item -LiteralPath $LogPath -ErrorAction SilentlyContinue
    if (-not $log -or $log.LastWriteTimeUtc -lt $StartedAt) { return }

    $patterns = @(
        'not enough (disk )?space|disk (is )?full|no space left',
        'Failed to write temp shader cache entry',
        'Building - Failed to write file'
    )
    $errors = foreach ($pattern in $patterns) {
        Select-String -LiteralPath $LogPath -Pattern $pattern -List -ErrorAction SilentlyContinue
    }
    if (-not $errors) { return }

    Write-Host '  Unity reported file write errors:' -ForegroundColor Red
    foreach ($entry in $errors) { Write-Host "    $($entry.Line.Trim())" }
    Write-Host '  Check free space and write access on the project drive before retrying.' -ForegroundColor Yellow
}

function Show-ProjectDiskSpace([string]$ProjectRoot) {
    try {
        $drive = [System.IO.DriveInfo]::new([System.IO.Path]::GetPathRoot($ProjectRoot))
        Write-Host ('  Project drive {0} has {1:N1} GiB available.' -f $drive.Name, ($drive.AvailableFreeSpace / 1GB))
    } catch [System.ArgumentException], [System.IO.IOException], [System.UnauthorizedAccessException] {
        # A network project path or an unavailable drive may not report free space.
    }
}

if ($MyInvocation.InvocationName -ne '.') {
$projectRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$taskCache = Join-Path $projectRoot 'LocalToolData'
foreach ($folder in @('Temp','LocalAppData','AppData','PackageCache','Logs','Crashes','DotNet','NuGet')) {
    New-Item -ItemType Directory -Force -Path (Join-Path $taskCache $folder) | Out-Null
}
# Process-scoped paths only; never change Windows' system-wide settings.
$env:TEMP = $env:TMP = Join-Path $taskCache 'Temp'
$env:LOCALAPPDATA = Join-Path $taskCache 'LocalAppData'
$env:APPDATA = Join-Path $taskCache 'AppData'
$env:UPM_CACHE_ROOT = Join-Path $taskCache 'PackageCache'
$env:UPM_LOG_PATH = Join-Path $taskCache 'Logs/upm.log'
$env:DOTNET_CLI_HOME = Join-Path $taskCache 'DotNet'
$env:NUGET_PACKAGES = Join-Path $taskCache 'NuGet'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
New-Item -ItemType Directory -Force -Path (Join-Path $projectRoot $LogDir) | Out-Null
$logPath = Join-Path $projectRoot (Join-Path $LogDir $LogName)
$unityArgs = @('-batchmode') + $(if ($NoQuit) { @() } else { @('-quit') }) + @('--burst-disable-compilation','-job-worker-count','1',
    '-projectPath',('"' + $projectRoot + '"'),
    '-logFile',('"' + $logPath + '"'),'-crash-report-folder',('"' + (Join-Path $taskCache 'Crashes') + '"'))
if ($Method) { $unityArgs += @('-executeMethod',$Method) }
if ($Graphics) { $unityArgs += '-force-d3d11' } else { $unityArgs += '-nographics' }
if ($SkipPortrait) { $unityArgs += '-skipHeroPortrait' }
if ($LowMemory) { $unityArgs += '-sidneyLowMemoryBuild' }
if ($ForceFullPlayer) { $unityArgs += '-sidneyForceFullPlayer' }
$unityArgs += $ExtraArgs
if (-not $UnityPath) { $UnityPath = Join-Path $projectRoot '../Toolchain/UnityPortable/Editor/Unity.exe' }
if (-not (Test-Path -LiteralPath $UnityPath)) { throw "Unity editor not found: $UnityPath" }
$unity = (Resolve-Path -LiteralPath $UnityPath).Path
$buildsLocalPlayer = $Method -eq 'SidneyHarbor.EditorTools.SidneyGameBuilder.PlayerOnly'
if ($buildsLocalPlayer) { Show-ProjectDiskSpace $projectRoot }
$startedAt = [datetime]::UtcNow
$process = Start-Process -FilePath $unity -ArgumentList $unityArgs -WindowStyle Hidden -PassThru
# Wait for the editor itself; Unity's long-lived licensing helper can outlive
# a successful batch build and must not keep this wrapper waiting forever.
if ($ShowProgress) {
    Wait-UnityWithProgress -Process $process -LogPath $logPath -StartedAt $startedAt
} else {
    $process.WaitForExit()
}
if ($buildsLocalPlayer -and $process.ExitCode -ne 0) {
    Show-PlayerWriteErrors -LogPath $logPath -StartedAt $startedAt
    Show-ProjectDiskSpace $projectRoot
}
Write-Output "Unity exit: $($process.ExitCode); log: $logPath"
exit $process.ExitCode
}
