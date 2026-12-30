# Drives the ride of Play Tutorial (SidTourDriveAudit) in the editor, without a window: the tutorial opens from the title
# screen, goes straight to its drive, and the car is followed to Beacon Avenue.  Writes checks.txt (the car must stay on
# the road, close to its route, and park), route.csv, trace.csv and a picture from above of every turn (the planned way in
# blue, the driven one in red).  Close the project in Unity first; takes about eight minutes.
# The folders must have no spaces in their path (Unity splits the argument), so they default to C:\sidride.
param(
    [string]$UnityPath = 'C:\Program Files\Unity\Hub\Editor\6000.6.4f1\Editor\Unity.exe',
    [int]$Fps = 30,                 # frames a second the ride is played at (a batch run's own frame times vary tenfold)
    [string]$Out = ''
)
$ErrorActionPreference = 'Stop'
if (-not $Out) { $Out = 'C:\sidride\run-' + (Get-Date -Format 'yyyyMMdd-HHmmss') }
if ($Out -match '\s') { throw 'The output folder must have no spaces in its path.' }
$save = $Out + '-save'
& (Join-Path $PSScriptRoot 'run_unity_on_d.ps1') -UnityPath $UnityPath -Graphics -NoQuit `
    -Method SidneyHarbor.Editor.SidTitleScreenRunner.RunInGame -LogDir LocalToolData/TourDrive -LogName ((Split-Path -Leaf $Out) + '.log') `
    -ExtraArgs @('-sidneyTourDriveAudit', $Out, '-sidneySaveDir', $save, '-sidneyTourDriveFps', "$Fps")
$code = $LASTEXITCODE
Write-Output ('Run: ' + $Out)
$checks = Join-Path $Out 'checks.txt'
if (Test-Path -LiteralPath $checks) { Get-Content -LiteralPath $checks }
exit $code
