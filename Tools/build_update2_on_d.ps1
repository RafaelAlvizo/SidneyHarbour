param(
    # Steps to run, in order. Default = the whole Update 2.0 pipeline.
    [string[]]$Steps = @('town','meshy','npc','housing','wardrobe','validate','player'),
    [switch]$KeepGoing
)
# Update 2.0 build pipeline. Every step is a separate Unity process (combined runs run out of
# memory on this machine), started through run_unity_on_d.ps1 so temp files, package caches,
# logs and crash reports stay on D:. Logs: Reports/Sidney/Update2/logs/<step>.log
$ErrorActionPreference = 'Stop'
$projectRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$runner = Join-Path $PSScriptRoot 'run_unity_on_d.ps1'
$logDir = 'Reports/Sidney/Update2/logs'
$table = [ordered]@{
    'compile'  = @{ m = 'SidneyHarbor.EditorTools.SidneyValidate.Run'; g = $false; x = @() }
    'town'     = @{ m = 'SidneyHarbor.EditorTools.SidneyGameBuilder.TownOnly'; g = $true; x = @('-sidneyKeepMap') }
    'meshy'    = @{ m = 'SidneyHarbor.EditorTools.SidneyMeshyExpansion.Install'; g = $false; x = @() }
    'npc'      = @{ m = 'SidneyHarbor.EditorTools.SidneyNpcAnimation.Install'; g = $false; x = @() }
    'housing'  = @{ m = 'SidneyHarbor.EditorTools.SidneyHousing.Install'; g = $false; x = @() }
    'wardrobe' = @{ m = 'SidneyHarbor.EditorTools.SidneyWardrobe.Install'; g = $false; x = @() }
    'portraits'= @{ m = 'SidneyHarbor.EditorTools.SidneyWardrobe.RenderPortraits'; g = $true; x = @() }
    'validate' = @{ m = 'SidneyHarbor.EditorTools.SidneyValidate.Run'; g = $false; x = @() }
    'inspect'  = @{ m = 'SidneyHarbor.EditorTools.SidneyInspect.Run'; g = $true; x = @() }
    'player'   = @{ m = 'SidneyHarbor.EditorTools.SidneyGameBuilder.PlayerOnly'; g = $false; x = @('-sidneyLowMemoryBuild') }
}
$failed = @()
# powershell -File passes "a,b,c" as one string
$Steps = @($Steps | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
foreach ($step in $Steps) {
    if (-not $table.Contains($step)) { throw "unknown step $step" }
    $t = $table[$step]
    $os = Get-CimInstance Win32_OperatingSystem
    Write-Output ("[{0}] {1}  (free commit {2:N1} GB, free RAM {3:N1} GB)" -f (Get-Date -Format 'HH:mm:ss'), $step, ($os.FreeVirtualMemory / 1MB), ($os.FreePhysicalMemory / 1MB))
    $params = @{ Method = $t.m; LogDir = $logDir; LogName = "$step.log"; ExtraArgs = $t.x }
    if ($t.g) { $params.Graphics = $true }
    & $runner @params | Out-Host
    $code = $LASTEXITCODE
    $log = Join-Path $projectRoot (Join-Path $logDir "$step.log")
    $bad = @()
    if (Test-Path $log) {
        $bad = Select-String -LiteralPath $log -Pattern 'error CS\d+|Compilation failed|Scripts have compiler errors|executeMethod class .* could not be found|Exception:|Out of memory|Crash!!!' |
            Select-Object -First 12 | ForEach-Object { $_.Line }
    } else { $bad = @('no log written') }
    if ($code -ne 0 -or $bad.Count -gt 0) {
        Write-Output "  FAILED (exit $code)"; $bad | ForEach-Object { Write-Output "    $_" }
        $failed += $step
        if (-not $KeepGoing) { break }
    } else { Write-Output "  ok" }
}
if ($failed.Count -gt 0) { Write-Output "FAILED steps: $($failed -join ', ')"; exit 1 }
Write-Output 'PIPELINE OK'
