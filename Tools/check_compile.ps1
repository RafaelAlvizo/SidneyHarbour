param(
    # Assembly-CSharp (the game) or Assembly-CSharp-Editor (the editor tools, compiled against the game's last build)
    [ValidateSet('Assembly-CSharp', 'Assembly-CSharp-Editor')] [string]$Assembly = 'Assembly-CSharp',
    [string]$UnityRoot = 'C:/Program Files/Unity/Hub/Editor/6000.6.4f1/Editor'
)
# A quick compile check without opening Unity (no editor licence needed): runs Unity's own C# compiler with the
# references and defines from Unity's last response file (Library/Bee/artifacts/*/<Assembly>.rsp) over the C# files in
# Assets today.  It only checks that the code compiles; Netcode's IL post-processing and Unity's own build still run when
# the editor builds the game.  Output goes to LocalToolData/CompileCheck.
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$rsp = Get-ChildItem -Path (Join-Path $root 'Library/Bee/artifacts') -Recurse -Filter ($Assembly + '.rsp') -ErrorAction SilentlyContinue |
    # A standalone build often wrote the most recent file. Editor-only checks need the editor defines.
    Sort-Object @{ Expression = { $_.Directory.Name -like '*E.dag' } }, LastWriteTime -Descending | Select-Object -First 1
if (-not $rsp) { throw "No $Assembly.rsp under Library/Bee/artifacts: open the project in Unity once first." }
$out = Join-Path $root 'LocalToolData/CompileCheck'
New-Item -ItemType Directory -Force -Path $out | Out-Null

$lines = Get-Content -LiteralPath $rsp.FullName
$keep = $lines | Where-Object { $_ -notmatch '^"Assets' -and $_ -notmatch '^-out:' -and $_ -notmatch '^-refout:' -and $_ -notmatch '^/additionalfile:' }
if ($Assembly -eq 'Assembly-CSharp-Editor') {
    # compile the editor tools against the game assembly built by this check (when there is one)
    $game = Join-Path $out 'Assembly-CSharp.dll'
    if (Test-Path -LiteralPath $game) { $keep = $keep | ForEach-Object { if ($_ -match '^-r:.*[\\/]Assembly-CSharp(\.ref)?\.dll"?$') { '-r:"' + $game + '"' } else { $_ } } }
}
$assets = Join-Path $root 'Assets'
$sources = Get-ChildItem -Path $assets -Recurse -Filter *.cs | Where-Object {
    $rel = $_.FullName.Substring($root.Length + 1).Replace('\', '/')
    $isEditor = $rel -match '/Editor/'
    if ($Assembly -eq 'Assembly-CSharp-Editor') { $isEditor } else { -not $isEditor }
} | ForEach-Object { '"' + $_.FullName.Substring($root.Length + 1).Replace('\', '/') + '"' }
$file = Join-Path $out ($Assembly + '.rsp')
$all = @($keep) + @('-out:"' + (Join-Path $out ($Assembly + '.dll')) + '"') + @($sources)
Set-Content -LiteralPath $file -Value $all -Encoding utf8
$dotnet = Join-Path $UnityRoot 'Data/NetCoreRuntime/dotnet.exe'
$csc = Join-Path $UnityRoot 'Data/DotNetSdk/sdk/8.0.318/Roslyn/bincore/csc.dll'
Push-Location $root
try {
    $result = & $dotnet exec $csc "@$file" 2>&1
    $code = $LASTEXITCODE
} finally { Pop-Location }
$errors = @($result | Where-Object { $_ -match ': error ' })
$errors | Select-Object -First 60 | ForEach-Object { Write-Output $_ }
Write-Output ("{0}: {1} source files, {2} errors, exit {3}" -f $Assembly, $sources.Count, $errors.Count, $code)
exit $code
