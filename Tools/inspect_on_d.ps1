param(
    [Parameter(Mandatory=$true)][string]$List,      # inspect list (lines: shot / obj / row / dump), relative to the project
    [string]$Out = 'Update2/inspect',               # output folder under Reports/Sidney
    [switch]$Graphics,                               # needed for rendered shots; dumps work without
    [string]$Pose = ''                               # optional -sidneyInspectPose clip
)
# SidneyInspect through the D:-only Unity wrapper (temp, caches and logs stay on D:).
$extra = @('-sidneyInspectList', $List, '-sidneyInspectOut', $Out)
if ($Pose) { $extra += @('-sidneyInspectPose', $Pose) }
$name = 'inspect-' + [IO.Path]::GetFileNameWithoutExtension($List) + '.log'
$params = @{ Method = 'SidneyHarbor.EditorTools.SidneyInspect.Run'; LogDir = 'Reports/Sidney/Update2/logs'; LogName = $name; ExtraArgs = $extra }
if ($Graphics) { $params.Graphics = $true }
& (Join-Path $PSScriptRoot 'run_unity_on_d.ps1') @params
exit $LASTEXITCODE
