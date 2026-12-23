# Plays Play Tutorial (Summer's 20 stops, SidSlideTourAudit) through in a test player with its own save folder, and
# writes the checks and a picture of each slide to LocalToolData/SlideTour/run-<time>.  Your own save is never touched.
# Build the player first (Tools/global.ps1 -Action BuildLocal puts it in Builds/Windows).
# -House house1 (or house2, house3, primrose ...): only the stops that differ from house to house, in that kind of house.
param([string]$Exe = '', [switch]$Dump, [string]$House = '')
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
if (-not $Exe) { $Exe = Join-Path $repo 'Builds/Windows/SidneyHarbor.exe' }
if (-not (Test-Path -LiteralPath $Exe)) { throw ('No player at ' + $Exe + ': build it first (see the top of this script).') }
$run = Join-Path $repo ('LocalToolData/SlideTour/run-' + (Get-Date -Format 'yyyyMMdd-HHmmss') + $(if ($House) { '-' + $House }))
$save = Join-Path $run 'save'
New-Item -ItemType Directory -Force -Path $save | Out-Null
Set-Content -LiteralPath (Join-Path $save 'sidney_settings.json') -Encoding ascii -Value '{"quality":1,"fps":30,"voiceOn":false,"music":0,"sfx":0,"ambience":0}'
$argsList = @('-force-d3d11','-screen-fullscreen','0','-screen-width','1600','-screen-height','900',
    '-sidneySaveDir',('"'+$save+'"'),'-sidneySlideTourAudit',('"'+$run+'"'),'-logFile',('"'+(Join-Path $run 'player.log')+'"'))
if ($House) { $argsList += @('-sidneySlideTourHouse', $House) }
if ($Dump) { $argsList += '-sidneySlideTourDump' }   # (every slide's UI, with its place on screen, to dump-XX.txt)
# (a visible window: a hidden one presents no frames, and its screenshots come out black)
$p = Start-Process -FilePath $Exe -ArgumentList $argsList -PassThru
if (-not $p.WaitForExit(720000)) { Stop-Process -Id $p.Id -ErrorAction SilentlyContinue; throw ('Timed out; inspect ' + $run) }
Write-Output ('Run: ' + $run)
$checks = Join-Path $run 'checks.txt'
if (Test-Path -LiteralPath $checks) { Get-Content -LiteralPath $checks }
exit $p.ExitCode
