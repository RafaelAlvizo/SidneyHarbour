param(
    [string]$Method = '',          # empty = just open the project (import/compile) and quit
    [string]$LogName = 'unity-d-drive.log',
    [switch]$Graphics,
    [switch]$SkipPortrait,
    [switch]$LowMemory,
    [switch]$ForceFullPlayer,
    [string]$LogDir = 'Reports/Sidney/TexturedHero',
    [string]$UnityPath = '',
    [string[]]$ExtraArgs = @()
)
$ErrorActionPreference = 'Stop'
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
$unityArgs = @('-batchmode','-quit','--burst-disable-compilation','-job-worker-count','1',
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
$process = Start-Process -FilePath $unity -ArgumentList $unityArgs -WindowStyle Hidden -PassThru
# Wait for the editor itself; Unity's long-lived licensing helper can outlive
# a successful batch build and must not keep this wrapper waiting forever.
$process.WaitForExit()
Write-Output "Unity exit: $($process.ExitCode); log: $logPath"
exit $process.ExitCode
