param([ValidateRange(0,1000)][int]$DelayMs=0,[string]$Exe='',[switch]$Classic,[switch]$RenderAll)
$ErrorActionPreference='Stop'
$repo=Split-Path -Parent $PSScriptRoot
if(-not $Exe){$Exe=Join-Path $repo 'LocalToolData/PlayerCollision/Player/SidneyHarbor.exe'}
$run=Join-Path $repo ('LocalToolData/PlayerCollision/run-'+$(if($Classic){'classic-'}else{'online-'})+$DelayMs+'ms-'+(Get-Date -Format 'yyyyMMdd-HHmmss'))
New-Item -ItemType Directory -Force -Path $run | Out-Null
Set-Content -LiteralPath (Join-Path $repo 'LocalToolData/PlayerCollision/latest.txt') -Value $run
$owned=[System.Collections.Generic.List[System.Diagnostics.Process]]::new()
try{
 if($DelayMs -gt 0){
  $hostPort=if($Classic){47115}else{7810}
  $proxy=Start-Process python -ArgumentList @('-u',('"'+(Join-Path $PSScriptRoot 'collision_latency_proxy.py')+'"'),'--delay-ms',$DelayMs,'--host-port',$hostPort) -WindowStyle Hidden -PassThru
  $owned.Add($proxy)
 }
 foreach($role in @('host','visitor','third')){
  $save=Join-Path $run ('save-'+$role);New-Item -ItemType Directory -Force -Path $save|Out-Null
  Set-Content -LiteralPath (Join-Path $save 'sidney_settings.json') -Encoding ascii -Value ('{"quality":0,"fps":30,"playerName":"'+$role+'","voiceOn":false}')
  $argsList=@('-force-d3d11','-screen-fullscreen','0','-screen-width','1024','-screen-height','768','-sidneySaveDir',('"'+$save+'"'),'-sidneyOnlineName',$role,'-sidneyCollisionAudit',$role,'-sidneyCollisionOut',('"'+$run+'"'),'-logFile',('"'+(Join-Path $run ($role+'.log'))+'"'))
  if(-not $RenderAll -and $role -ne 'host'){$argsList+=@('-batchmode','-nographics')}
  if($Classic){
   $port=if($DelayMs -gt 0 -and $role -ne 'host'){if($role -eq 'visitor'){7811}else{7812}}else{47115}
   $argsList+=@('-sidneyCollisionTransport','classic','-sidneyClassicListen','127.0.0.1','-sidneyCollisionClassicPort',$port)
  }elseif($role -eq 'host'){$argsList+=@('-sidneyOnlineHostLan','7810','-sidneyOnlineListen','127.0.0.1')}
  else{$port=if($DelayMs -gt 0){if($role -eq 'visitor'){7811}else{7812}}else{7810};$argsList+=@('-sidneyOnlineJoinLan',('127.0.0.1:'+$port))}
  $proc=Start-Process -FilePath $Exe -ArgumentList $argsList -WindowStyle Hidden -PassThru
  $owned.Add($proc);Write-Output ($role+' pid='+$proc.Id)
  if($role -eq 'host'){Start-Sleep -Seconds 10}
 }
 $until=[DateTime]::UtcNow.AddMinutes(7)
 $rejoined=$false
 while(@($owned|Where-Object {$_.ProcessName -eq 'SidneyHarbor' -and -not $_.HasExited}).Count){
  if(-not $rejoined -and (Test-Path -LiteralPath (Join-Path $run 'ready-rejoin'))){
   $argsList=$argsList | ForEach-Object {if($_ -eq 'third'){'rejoin'}elseif($_ -eq ('"'+(Join-Path $run 'third.log')+'"')){('"'+(Join-Path $run 'rejoin.log')+'"')}else{$_}}
   $rejoin=Start-Process -FilePath $Exe -ArgumentList $argsList -WindowStyle Hidden -PassThru
   $owned.Add($rejoin);$rejoined=$true
  }
  if([DateTime]::UtcNow -gt $until){throw 'Collision test timed out'}
  foreach($proc in $owned){if($proc.ProcessName -eq 'SidneyHarbor' -and $proc.HasExited -and $proc.ExitCode -ne 0){throw ('Test copy failed: '+$proc.Id)}}
  Start-Sleep -Milliseconds 500
 }
 $checks=@(Get-ChildItem -LiteralPath $run -Filter '*-checks.txt'|Get-Content)
 Write-Output ('Run: '+$run)
 Write-Output ('Checks='+$checks.Count+'; failures='+@($checks|Where-Object {$_ -match '^FAIL'}).Count)
 if(@(Get-ChildItem -LiteralPath $run -Filter '*-checks.txt').Count -ne 4 -or $checks -match '^FAIL'){throw 'Collision acceptance failed'}
}finally{foreach($proc in $owned){if(-not $proc.HasExited){Stop-Process -Id $proc.Id -ErrorAction SilentlyContinue}}}
