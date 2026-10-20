param([ValidateSet('inspect','housing','environment','navigation','validate','traffic','player','finalize')][string]$Step = 'player')
$ErrorActionPreference = 'Stop'
if ($Step -eq 'finalize') {
    foreach ($phase in @('environment','navigation','traffic','validate','player')) {
        & powershell -NoProfile -File $PSCommandPath -Step $phase
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    }
    exit 0
}
$methods = @{
    inspect = 'SidneyHarbor.EditorTools.SidneyTownOverhaul.Inspect'
    housing = 'SidneyHarbor.EditorTools.SidneyHousing.Install'
    environment = 'SidneyHarbor.EditorTools.SidneyTownOverhaul.Environment'
    navigation = 'SidneyHarbor.EditorTools.SidneyTownOverhaul.Navigation'
    validate = 'SidneyHarbor.EditorTools.SidneyValidate.Run'
    traffic = 'SidneyHarbor.EditorTools.SidTrafficCheck.Run'
    player = 'SidneyHarbor.EditorTools.SidneyGameBuilder.PlayerOnly'
}
& (Join-Path $PSScriptRoot 'run_unity_on_d.ps1') -Method $methods[$Step] -LowMemory -LogDir 'Reports/Sidney/TownOverhaul' -LogName ($Step + '-build.log')
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
$projectRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$log = Join-Path $projectRoot ('Reports/Sidney/TownOverhaul/' + $Step + '-build.log')
$errors = Select-String -LiteralPath $log -Pattern 'error CS\d+|Compilation failed|Exception:|Build completed with a result of .Failed|Crash!!!'
if ($errors) { $errors | Select-Object -First 12; exit 1 }
exit 0
