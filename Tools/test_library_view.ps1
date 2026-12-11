# Plays the Sidney Library's fixed view (SidLibraryViewAudit) in a test player with its own save folder, and writes the
# checks and the pictures to LocalToolData/LibraryView/run-<time>: going in and out, the camera locked and given back,
# the author's books clicked on themselves (the link goes to a stand-in: no browser opens), the card that says where a
# click leads, the sign, the Exit button.  Your own save and settings are never touched.
# Build the player first (and the open room, when the library's room was rebuilt):
#   Tools/run_unity_on_d.ps1 -Method SidneyHarbor.EditorTools.SidneyLibraryOpenRoom.Build
#   Tools/run_unity_on_d.ps1 -Method SidneyHarbor.EditorTools.SidneyGameBuilder.PlayerOnly -LowMemory
param([string]$Exe = '')
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
if (-not $Exe) { $Exe = Join-Path $repo 'Builds/Windows/SidneyHarbor.exe' }
if (-not (Test-Path -LiteralPath $Exe)) { throw ('No test player at ' + $Exe + ': build it first (see the top of this script).') }
$run = Join-Path $repo ('LocalToolData/LibraryView/run-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
$save = Join-Path $run 'save'
New-Item -ItemType Directory -Force -Path $save | Out-Null
Set-Content -LiteralPath (Join-Path $save 'sidney_settings.json') -Encoding ascii -Value '{"quality":1,"fps":30,"voiceOn":false,"music":0,"sfx":0,"ambience":0}'
$argsList = @('-force-d3d11','-screen-fullscreen','0','-screen-width','1600','-screen-height','900','-sidneyClickMove',
    '-sidneySaveDir',('"'+$save+'"'),'-sidneyLibraryViewAudit',('"'+$run+'"'),'-logFile',('"'+(Join-Path $run 'player.log')+'"'))
# (a visible window: a hidden one presents no frames)
$p = Start-Process -FilePath $Exe -ArgumentList $argsList -PassThru
if (-not $p.WaitForExit(640000)) { Stop-Process -Id $p.Id -ErrorAction SilentlyContinue; throw ('Timed out; inspect ' + $run) }
Write-Output ('Run: ' + $run)
$checks = Join-Path $run 'checks.txt'
if (Test-Path -LiteralPath $checks) { Get-Content -LiteralPath $checks }
exit $p.ExitCode
