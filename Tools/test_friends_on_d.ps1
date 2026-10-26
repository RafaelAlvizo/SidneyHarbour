param(
    [int]$Width = 960, [int]$Height = 540,
    [string]$Exe = ''
)
# Runs the built game once with -sidneyFriendsTest (Assets/Sidney/Scripts/Game/Social/SidFriendsTest.cs) against the real
# Firebase project: it makes three throwaway accounts (sidtest-<id>-a/b/c@example.com), runs every friends operation and
# the database rules' refusals, and deletes the accounts again. Needs a fresh PlayerOnly build and the database rules
# from Docs/firebase/database.rules.json published. Everything stays on D: (LocalToolData/Friends/test/<time>).
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
if (-not $Exe) { $Exe = Join-Path $root 'Builds/Windows/SidneyHarbor.exe' }
if (-not (Test-Path -LiteralPath $Exe)) { throw "Build the player first: $Exe" }
$out = Join-Path $root ('LocalToolData/Friends/test/' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
$save = Join-Path $out 'save'
New-Item -ItemType Directory -Force -Path $save | Out-Null
$env:TEMP = $env:TMP = Join-Path $root 'LocalToolData/Temp'
Set-Content -LiteralPath (Join-Path $save 'sidney_settings.json') -Value '{"quality":0,"fps":30}' -Encoding ascii
$argList = @('-screen-width', $Width, '-screen-height', $Height, '-screen-fullscreen', '0', '-force-d3d11',
    '-logFile', ('"' + (Join-Path $out 'player.log') + '"'), '-sidneySaveDir', ('"' + $save + '"'),
    '-sidneyFriendsTest', '-sidneyFriendsOut', ('"' + $out + '"'))
$p = Start-Process -FilePath $Exe -ArgumentList $argList -PassThru
Write-Host ("friends test started (pid {0})" -f $p.Id)
# the test stops itself after 5 minutes (and deletes its accounts); this is only the backstop
$deadline = (Get-Date).AddMinutes(8)
while (-not $p.HasExited -and (Get-Date) -lt $deadline) { Start-Sleep -Seconds 2 }
if (-not $p.HasExited) { Write-Output 'still running after 8 min, stopping it'; Stop-Process -Id $p.Id -Force }
$checks = Join-Path $out 'checks.txt'
if (-not (Test-Path $checks)) { Write-Output "no checks.txt (see $out/player.log)"; exit 2 }
Get-Content $checks
Write-Output "results: $out"
if (Select-String -LiteralPath $checks -Pattern '^FAIL' -Quiet) { exit 1 }
