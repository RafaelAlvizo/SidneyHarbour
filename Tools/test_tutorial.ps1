# Plays the tutorial through once (SidTutorialAudit) in a test player with its own save folder, and writes the
# checks and a screenshot of each step to LocalToolData/Tutorial/run-<time>.  Your own save is never touched.
# Build the test player first:
#   Tools/run_unity_on_d.ps1 -Method SidneyHarbor.EditorTools.SidneyGameBuilder.PlayerOnly -LowMemory `
#       -ExtraArgs @('-sidneyPlayerOutput','"<repo>\LocalToolData\Tutorial\Player\SidneyHarbor.exe"')
#
# -ClickMove plays it with the point and click controls of the pov update (clicking where to walk and on each thing to
# use), the way players have them by default; without it the classic keyboard controls are used, as before.
param([string]$Exe = '', [switch]$ClickMove)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
if (-not $Exe) { $Exe = Join-Path $repo 'LocalToolData/Tutorial/Player/SidneyHarbor.exe' }
if (-not (Test-Path -LiteralPath $Exe)) { throw ('No test player at ' + $Exe + ': build it first (see the top of this script).') }
$run = Join-Path $repo ('LocalToolData/Tutorial/run-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
$save = Join-Path $run 'save'
New-Item -ItemType Directory -Force -Path $save | Out-Null
Set-Content -LiteralPath (Join-Path $save 'sidney_settings.json') -Encoding ascii -Value '{"quality":1,"fps":30,"voiceOn":false,"music":0,"sfx":0,"ambience":0}'
$argsList = @('-force-d3d11','-screen-fullscreen','0','-screen-width','1600','-screen-height','900',
    '-sidneySaveDir',('"'+$save+'"'),'-sidneyTutorialAudit',('"'+$run+'"'),'-logFile',('"'+(Join-Path $run 'player.log')+'"'))
if ($ClickMove) { $argsList += '-sidneyClickMove' }
# (a visible window: a hidden one presents no frames, and its screenshots come out black)
$p = Start-Process -FilePath $Exe -ArgumentList $argsList -PassThru
if (-not $p.WaitForExit(600000)) { Stop-Process -Id $p.Id -ErrorAction SilentlyContinue; throw ('Timed out; inspect ' + $run) }
Write-Output ('Run: ' + $run)
$checks = Join-Path $run 'checks.txt'
if (Test-Path -LiteralPath $checks) { Get-Content -LiteralPath $checks }
exit $p.ExitCode
