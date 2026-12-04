# Plays with the point and click controls of the pov update (SidClickMoveAudit) in a test player with its own save
# folder, and writes the checks and the pictures (both camera views, Follow and Town Overview, on Beacon Avenue, Bevan
# Avenue, the roundabout and the harbour promenade, plus Town Overview panned, zoomed in and out) to
# LocalToolData/ClickMove/run-<time>.  Your own save and settings are never touched.
# Build the test player first:
#   Tools/run_unity_on_d.ps1 -Method SidneyHarbor.EditorTools.SidneyGameBuilder.PlayerOnly -LowMemory `
#       -ExtraArgs @('-sidneyPlayerOutput','"<repo>\LocalToolData\ClickMove\Player\SidneyHarbor.exe"')
param([string]$Exe = '')
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
if (-not $Exe) { $Exe = Join-Path $repo 'LocalToolData/ClickMove/Player/SidneyHarbor.exe' }
if (-not (Test-Path -LiteralPath $Exe)) { throw ('No test player at ' + $Exe + ': build it first (see the top of this script).') }
$run = Join-Path $repo ('LocalToolData/ClickMove/run-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
$save = Join-Path $run 'save'
New-Item -ItemType Directory -Force -Path $save | Out-Null
Set-Content -LiteralPath (Join-Path $save 'sidney_settings.json') -Encoding ascii -Value '{"quality":1,"fps":30,"voiceOn":false,"music":0,"sfx":0,"ambience":0}'
$argsList = @('-force-d3d11','-screen-fullscreen','0','-screen-width','1600','-screen-height','900',
    '-sidneySaveDir',('"'+$save+'"'),'-sidneyClickMoveAudit',('"'+$run+'"'),'-logFile',('"'+(Join-Path $run 'player.log')+'"'))
# (a visible window: a hidden one presents no frames, and its screenshots come out black)
$p = Start-Process -FilePath $Exe -ArgumentList $argsList -PassThru
if (-not $p.WaitForExit(640000)) { Stop-Process -Id $p.Id -ErrorAction SilentlyContinue; throw ('Timed out; inspect ' + $run) }
Write-Output ('Run: ' + $run)
$checks = Join-Path $run 'checks.txt'
if (Test-Path -LiteralPath $checks) { Get-Content -LiteralPath $checks }
exit $p.ExitCode
