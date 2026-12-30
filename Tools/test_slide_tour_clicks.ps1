# Clicks through Play Tutorial (SidSlideTourClickAudit) in a test player with its own save folder: every click of
# Continue, Previous and Skip Tutorial is made with a pointer that goes through the game's event system (not by calling
# the button), four times through the tutorial: at reading pace, without waiting, as taps, and back and forth near the
# ends of the buttons.  Each click must take the tutorial one step, the first time.  Writes checks.txt to
# LocalToolData/SlideTourClicks/run-<time>.  Your own save is never touched, and the window need not stay in front.
# Build the player first (Tools/global.ps1 -Action BuildLocal puts it in Builds/Windows).  Takes about ten minutes.
param([string]$Exe = '', [int]$Fps = 30)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
if (-not $Exe) { $Exe = Join-Path $repo 'Builds/Windows/SidneyHarbor.exe' }
if (-not (Test-Path -LiteralPath $Exe)) { throw ('No player at ' + $Exe + ': build it first (see the top of this script).') }
$run = Join-Path $repo ('LocalToolData/SlideTourClicks/run-' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + $Fps + 'fps')
$save = Join-Path $run 'save'
New-Item -ItemType Directory -Force -Path $save | Out-Null
Set-Content -LiteralPath (Join-Path $save 'sidney_settings.json') -Encoding ascii -Value ('{"quality":1,"fps":' + $Fps + ',"voiceOn":false,"music":0,"sfx":0,"ambience":0}')
# (-sidneyClickMove: point and click, the cursor free, as players have it)
$argsList = @('-force-d3d11','-screen-fullscreen','0','-screen-width','1600','-screen-height','900',
    '-sidneySaveDir',('"'+$save+'"'),'-sidneySlideTourClicks',('"'+$run+'"'),'-sidneyClickMove','-logFile',('"'+(Join-Path $run 'player.log')+'"'))
$p = Start-Process -FilePath $Exe -ArgumentList $argsList -PassThru
if (-not $p.WaitForExit(1800000)) { Stop-Process -Id $p.Id -ErrorAction SilentlyContinue; throw ('Timed out; inspect ' + $run) }
Write-Output ('Run: ' + $run)
$checks = Join-Path $run 'checks.txt'
if (Test-Path -LiteralPath $checks) { Get-Content -LiteralPath $checks }
exit $p.ExitCode
