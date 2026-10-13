param([string]$UnityPath = 'D:\WORK\VIDEOGAMES\SidneyHarbor\Toolchain\UnityPortable\Editor\Unity.exe')
$ErrorActionPreference = 'Stop'
$projectRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
if (-not (Test-Path -LiteralPath $UnityPath)) { throw 'Unity editor not found. Pass -UnityPath to an installed Unity 6000.6.4f1 editor.' }
New-Item -ItemType Directory -Force -Path (Join-Path $projectRoot 'Reports') | Out-Null
$arguments = @('-batchmode', '-quit', '-force-d3d11', '--burst-disable-compilation', '-projectPath', ('"' + $projectRoot + '"'), '-executeMethod', 'HarborBuild.BuildAll', '-logFile', ('"' + (Join-Path $projectRoot 'Reports\unity-build.log') + '"'))
$process = Start-Process -FilePath $UnityPath -ArgumentList $arguments -WindowStyle Hidden -PassThru -Wait
if ($process.ExitCode -ne 0) { throw 'Unity build failed. See Reports\unity-build.log.' }
Write-Output (Join-Path $projectRoot 'Builds\Windows\SidneyHarbor.exe')
