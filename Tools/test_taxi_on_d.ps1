param([int]$Minutes = 20)
# Taxi acceptance audit (SidTaxiAudit): calling, arrival, boarding, full trips, hopping out early,
# calling again straight away, walking off, following the player, a blocked cab, teleporting mid-ride
# and repeated call/cancel cycles, in live traffic. Isolated save on D:, report in Reports/Sidney/TaxiAudit.
$save = Join-Path (Resolve-Path (Join-Path $PSScriptRoot '..')).Path 'LocalToolData/TaxiAuditSave'
& (Join-Path $PSScriptRoot 'test_update2_on_d.ps1') -Flag '-sidneyTaxiAudit' -ReportDir 'Reports/Sidney/TaxiAudit' -Minutes $Minutes -ExtraArgs @('-sidneySaveDir', ('"' + $save + '"'))
exit $LASTEXITCODE
