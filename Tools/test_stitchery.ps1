# Plays The Stitchery (Docs/SH-077.md) in a test player with its own save folder, and writes the checks and pictures to
# LocalToolData/Stitchery/run-<time>: the fixed view, the checkout with its cashier and the hoop display
# (SidStitcheryViewAudit), or with -Room the aisles, chairs and points on foot (SidStitcheryAudit).
# Build the player first (Tools/global.ps1 -Action BuildLocal).
param([string]$Exe = '', [switch]$Room)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
if (-not $Exe) { $Exe = Join-Path $repo 'Builds/Windows/SidneyHarbor.exe' }
if (-not (Test-Path -LiteralPath $Exe)) { throw ('No test player at ' + $Exe + ': build it first (see the top of this script).') }
$run = Join-Path $repo ('LocalToolData/Stitchery/run-' + (Get-Date -Format 'yyyyMMdd-HHmmss') + $(if ($Room) { '-room' }))
$save = Join-Path $run 'save'
New-Item -ItemType Directory -Force -Path $save | Out-Null
Set-Content -LiteralPath (Join-Path $save 'sidney_settings.json') -Encoding ascii -Value '{"quality":1,"fps":30,"voiceOn":false,"music":0,"sfx":0,"ambience":0}'
$argsList = @('-force-d3d11','-screen-fullscreen','0','-screen-width','1600','-screen-height','900',$(if ($Room) { '-sidneyNoop' } else { '-sidneyClickMove' }),
    '-sidneySaveDir',('"'+$save+'"'),$(if ($Room) { '-sidneyStitcheryAudit' } else { '-sidneyStitcheryViewAudit' }),('"'+$run+'"'),'-logFile',('"'+(Join-Path $run 'player.log')+'"'))
# (a visible window: a hidden one presents no frames)
$p = Start-Process -FilePath $Exe -ArgumentList $argsList -PassThru
if (-not $p.WaitForExit(420000)) { Stop-Process -Id $p.Id -ErrorAction SilentlyContinue; throw ('Timed out; inspect ' + $run) }
Write-Output ('Run: ' + $run)
$checks = Join-Path $run 'checks.txt'
if (Test-Path -LiteralPath $checks) { Get-Content -LiteralPath $checks }
exit $p.ExitCode
