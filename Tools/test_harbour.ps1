# Runs the managed checks against the project's two Unity assemblies. -PlayMode
# also opens the actual Sidney scene in a batch editor with an isolated save.
param(
    [switch]$PlayMode,
    [switch]$Graphics,
    [string]$UnityRoot = ''
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
if (-not $UnityRoot) { $UnityRoot = Join-Path $project '../Toolchain/UnityPortable/Editor' }
$editor = (Resolve-Path -LiteralPath $UnityRoot).Path
$data = Join-Path $editor 'Data'
$oldMonoPath = $env:MONO_PATH
$oldProcessorCount = $env:DOTNET_PROCESSOR_COUNT
Push-Location $project
try {
    $env:DOTNET_PROCESSOR_COUNT = '2'
    foreach ($assembly in @('Assembly-CSharp', 'Assembly-CSharp-Editor')) {
        & "$PSScriptRoot/check_compile.ps1" -UnityRoot $editor -Assembly $assembly
        if ($LASTEXITCODE -ne 0) { throw "Compile failed for $assembly" }
    }
    $dir = Join-Path $project 'LocalToolData/CompileCheck'
    $mono = Join-Path $data 'MonoBleedingEdge/bin/mono.exe'
    $lib = Join-Path $data 'MonoBleedingEdge/lib/mono/4.5'
    $env:MONO_PATH = "$dir;$data/Managed/UnityEngine;$data/Managed;$project/Library/ScriptAssemblies"
    $runner = @'
using System;
using System.Reflection;
class HarbourRules {
    static int Main() {
        int failed = 0;
        var type = Assembly.Load("Assembly-CSharp").GetType("SidneyHarbor.Game.SidHarbourAudit", true);
        Action<bool,string> check = (ok,s) => {
            Console.WriteLine((ok ? "PASS " : "FAIL ") + s);
            if (!ok) failed++;
        };
        type.GetMethod("Rules", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[]{check});
        return failed;
    }
}
'@
    Set-Content -LiteralPath "$dir/HarbourRules.cs" -Value $runner -Encoding ascii
    & $mono "$lib/mcs.exe" "-out:$dir/HarbourRules.exe" "$dir/HarbourRules.cs"
    if ($LASTEXITCODE -ne 0) { throw 'Could not build the harbour checks' }
    & $mono "$dir/HarbourRules.exe"
    if ($LASTEXITCODE -ne 0) { throw 'Harbour checks failed' }
    if ($PlayMode) {
        $save = 'LocalToolData/harbour-' + (Get-Date -Format 'yyyyMMdd-HHmmss')
        $options = @{
            Method = 'SidneyHarbor.Editor.SidneyBoatAuditRunner.Run'
            UnityPath = Join-Path $editor 'Unity.exe'
            Graphics = $Graphics
            LogDir = 'LocalToolData'
            LogName = 'harbour50.log'
            NoQuit = $true
            ExtraArgs = @('-sidneyHarbourAudit', '-sidneySaveDir', $save, '-sidneyUncapped')
        }
        & "$PSScriptRoot/run_unity_on_d.ps1" @options
        if ($LASTEXITCODE -ne 0 -or !(Select-String -Path LocalToolData/harbour50.log -Pattern 'HARBOUR_CHECK finished failures=0' -Quiet)) {
            throw 'Play Mode checks failed. See LocalToolData/harbour50.log'
        }
    }
} finally {
    $env:MONO_PATH = $oldMonoPath
    $env:DOTNET_PROCESSOR_COUNT = $oldProcessorCount
    Pop-Location
}
