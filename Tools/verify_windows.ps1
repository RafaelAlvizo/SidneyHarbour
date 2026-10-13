param([switch]$SkipInput)
$ErrorActionPreference='Stop'
$gameRoot=(Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$playerPath=Join-Path $gameRoot 'Builds\Windows\SidneyHarbor.exe'
$cozyReport=Join-Path $gameRoot 'Reports\CozyCheck'
$cozyArgs=@('-harborCozyTest','-harborReportDir',('"'+$cozyReport+'"'),'-screen-fullscreen','0','-screen-width','1600','-screen-height','900','-logFile',('"'+(Join-Path $gameRoot 'Reports\cozy-player-final.log')+'"'))
$cozyProcess=Start-Process -FilePath $playerPath -ArgumentList $cozyArgs -PassThru -Wait
if($cozyProcess.ExitCode -ne 0){throw 'Cozy city verification failed. See Reports\CozyCheck.'}
$cityReport=Join-Path $gameRoot 'Reports\CityCheck'
$cityArgs=@('-harborCityTest','-harborReportDir',('"'+$cityReport+'"'),'-screen-fullscreen','0','-screen-width','1600','-screen-height','900','-logFile',('"'+(Join-Path $gameRoot 'Reports\city-player-final.log')+'"'))
$cityProcess=Start-Process -FilePath $playerPath -ArgumentList $cityArgs -PassThru -Wait
if($cityProcess.ExitCode -ne 0){throw 'City verification failed. See Reports\CityCheck.'}
$reportPath=Join-Path $gameRoot 'Reports\ReleaseCheck'
$playerArgs=@('-harborSmoke','-harborReportDir',('"'+$reportPath+'"'),'-screen-fullscreen','0','-screen-width','1600','-screen-height','900','-logFile',('"'+(Join-Path $gameRoot 'Reports\player-release.log')+'"'))
# This is the interactive game window under test; it must be visible to render.
$playerProcess=Start-Process -FilePath $playerPath -ArgumentList $playerArgs -PassThru -Wait
if($playerProcess.ExitCode -ne 0){throw 'Rendered playthrough failed. See Reports\ReleaseCheck.'}
if(-not $SkipInput){
    & python (Join-Path $PSScriptRoot 'check_input.py')
    if($LASTEXITCODE -ne 0){throw 'Keyboard/mouse verification failed. See Reports\InputCheck.'}
}
& python (Join-Path $PSScriptRoot 'package_windows.py')
if($LASTEXITCODE -ne 0){throw 'Packaging failed.'}
if(-not $SkipInput){
    & python (Join-Path $PSScriptRoot 'report_verification.py')
    if($LASTEXITCODE -ne 0){throw 'Verification report or archive validation failed.'}
}
