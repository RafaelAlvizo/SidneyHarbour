"""Fast C# compile check without starting the Unity editor.

Compiles the runtime scripts (player defines) and then the editor scripts
(UNITY_EDITOR) with Unity's bundled Roslyn, against the editor's engine
modules and the package assemblies in Library/ScriptAssemblies.  Uses a few
hundred MB of memory instead of the several GB a batchmode Unity needs, and
keeps every temporary file on D: (LocalToolData/compile).

Usage:  python Tools/compile_check.py [--warnings]
Exit code 0 = both assemblies compile.
"""
import glob
import os
import subprocess
import sys
import time

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..'))
DATA = os.path.abspath(os.path.join(ROOT, '..', 'Toolchain', 'UnityPortable', 'Editor', 'Data'))
OUT = os.path.join(ROOT, 'LocalToolData', 'compile', 'run%d' % os.getpid())
LOCK = os.path.join(ROOT, 'LocalToolData', 'compile', '.lock')
DOTNET = os.path.join(DATA, 'NetCoreRuntime', 'dotnet.exe')
CSC = glob.glob(os.path.join(DATA, 'DotNetSdk', 'sdk', '*', 'Roslyn', 'bincore', 'csc.dll'))[0]
LIB = os.path.join(ROOT, 'Library', 'ScriptAssemblies')

COMMON_DEFINES = ['UNITY_6000_0_OR_NEWER', 'UNITY_2023_1_OR_NEWER', 'UNITY_2022_3_OR_NEWER',
                  'UNITY_2021_3_OR_NEWER', 'UNITY_2020_3_OR_NEWER', 'UNITY_STANDALONE_WIN',
                  'UNITY_STANDALONE', 'PLATFORM_STANDALONE_WIN', 'UNITY_POST_PROCESSING_STACK_V2',
                  'NET_STANDARD_2_1', 'NET_STANDARD', 'ENABLE_LEGACY_INPUT_MANAGER', 'CSHARP_7_3_OR_NEWER']


def sources(editor):
    files = []
    for path in glob.glob(os.path.join(ROOT, 'Assets', '**', '*.cs'), recursive=True):
        parts = os.path.normpath(path).split(os.sep)
        if ('Editor' in parts) == editor:
            files.append(path)
    return sorted(files)


def engine_refs(editor):
    managed = os.path.join(DATA, 'Managed', 'UnityEngine')
    refs = glob.glob(os.path.join(managed, 'UnityEngine*.dll'))
    if editor:
        refs += glob.glob(os.path.join(managed, 'UnityEditor*.dll'))
    refs.append(os.path.join(DATA, 'NetStandard', 'ref', '2.1.0', 'netstandard.dll'))
    pkgs = ['UnityEngine.UI.dll', 'Unity.Postprocessing.Runtime.dll', 'Unity.TextMeshPro.dll',
            # online play (SidOnline / SidNetPlayer): Netcode for GameObjects + Multiplayer Services
            'Unity.Netcode.Runtime.dll', 'Unity.Networking.Transport.dll', 'Unity.Collections.dll',
            'Unity.Services.Core.dll', 'Unity.Services.Authentication.dll', 'Unity.Services.Multiplayer.dll']
    if editor:
        pkgs += ['UnityEditor.UI.dll', 'Unity.Postprocessing.Editor.dll', 'Unity.TextMeshPro.Editor.dll']
    refs += [os.path.join(LIB, p) for p in pkgs if os.path.exists(os.path.join(LIB, p))]
    return refs


def compile_one(name, editor, extra_refs, warnings):
    os.makedirs(OUT, exist_ok=True)
    defines = COMMON_DEFINES + (['UNITY_EDITOR', 'UNITY_EDITOR_WIN'] if editor else [])
    rsp = os.path.join(OUT, name + '.rsp')
    out_dll = os.path.join(OUT, name + '.dll')
    with open(rsp, 'w', encoding='utf-8') as f:
        f.write('-target:library\n-nologo\n-nostdlib+\n-langversion:9.0\n-unsafe+\n-deterministic\n')
        f.write('-nowarn:0169,0649,0414,0618,0672,0108,0114\n')
        f.write('-out:"%s"\n' % out_dll)
        f.write('-define:%s\n' % ';'.join(defines))
        for r in engine_refs(editor) + extra_refs:
            f.write('-r:"%s"\n' % r)
        for s in sources(editor):
            f.write('"%s"\n' % s)
    env = dict(os.environ)
    tmp = os.path.join(ROOT, 'LocalToolData', 'Temp')
    os.makedirs(tmp, exist_ok=True)
    env.update(TEMP=tmp, TMP=tmp, DOTNET_CLI_HOME=os.path.join(ROOT, 'LocalToolData', 'DotNet'),
               DOTNET_SKIP_FIRST_TIME_EXPERIENCE='1', DOTNET_CLI_TELEMETRY_OPTOUT='1')
    proc = subprocess.run([DOTNET, CSC, '@' + rsp], capture_output=True, text=True, env=env)
    lines = (proc.stdout + proc.stderr).splitlines()
    errors = [l for l in lines if ': error ' in l]
    warns = [l for l in lines if ': warning ' in l]
    shown = errors + (warns if warnings else [])
    for l in shown:
        print(l.replace(ROOT + os.sep, ''))
    print('%s: %s (%d errors, %d warnings, %d files)' % (
        name, 'OK' if proc.returncode == 0 else 'FAILED', len(errors), len(warns), len(sources(editor))))
    return proc.returncode == 0, out_dll


def acquire_lock():
    # One compile at a time: this machine has little free commit memory.
    os.makedirs(os.path.dirname(LOCK), exist_ok=True)
    deadline = time.time() + 1200
    while True:
        try:
            fd = os.open(LOCK, os.O_CREAT | os.O_EXCL | os.O_WRONLY)
            os.write(fd, str(os.getpid()).encode()); os.close(fd)
            return
        except FileExistsError:
            try:
                if time.time() - os.path.getmtime(LOCK) > 600:   # stale lock from a killed run
                    os.remove(LOCK); continue
            except OSError:
                pass
            if time.time() > deadline:
                print('compile_check: timed out waiting for another compile'); sys.exit(2)
            time.sleep(3)


def release_lock():
    import shutil
    try: os.remove(LOCK)
    except OSError: pass
    shutil.rmtree(OUT, ignore_errors=True)


def main():
    acquire_lock()
    try:
        run()
    finally:
        release_lock()


def run():
    warnings = '--warnings' in sys.argv
    ok_rt, rt_dll = compile_one('Assembly-CSharp', False, [], warnings)
    if not ok_rt:
        raise SystemExit(1)
    # Editor scripts see the runtime assembly compiled WITH UNITY_EDITOR.
    ok_ed_rt, ed_rt_dll = compile_runtime_for_editor(warnings)
    if not ok_ed_rt:
        raise SystemExit(1)
    ok_ed, _ = compile_one('Assembly-CSharp-Editor', True, [ed_rt_dll], warnings)
    raise SystemExit(0 if ok_ed else 1)


def compile_runtime_for_editor(warnings):
    """Runtime scripts again, with UNITY_EDITOR defined (that is how the editor sees them)."""
    os.makedirs(OUT, exist_ok=True)
    name = 'Assembly-CSharp.EditorView'
    rsp = os.path.join(OUT, name + '.rsp')
    out_dll = os.path.join(OUT, name + '.dll')
    defines = COMMON_DEFINES + ['UNITY_EDITOR', 'UNITY_EDITOR_WIN']
    with open(rsp, 'w', encoding='utf-8') as f:
        f.write('-target:library\n-nologo\n-nostdlib+\n-langversion:9.0\n-unsafe+\n')
        f.write('-nowarn:0169,0649,0414,0618,0672,0108,0114\n')
        f.write('-out:"%s"\n' % out_dll)
        f.write('-define:%s\n' % ';'.join(defines))
        for r in engine_refs(True):
            f.write('-r:"%s"\n' % r)
        for s in sources(False):
            f.write('"%s"\n' % s)
    env = dict(os.environ)
    tmp = os.path.join(ROOT, 'LocalToolData', 'Temp')
    env.update(TEMP=tmp, TMP=tmp, DOTNET_CLI_HOME=os.path.join(ROOT, 'LocalToolData', 'DotNet'),
               DOTNET_SKIP_FIRST_TIME_EXPERIENCE='1', DOTNET_CLI_TELEMETRY_OPTOUT='1')
    proc = subprocess.run([DOTNET, CSC, '@' + rsp], capture_output=True, text=True, env=env)
    lines = (proc.stdout + proc.stderr).splitlines()
    errors = [l for l in lines if ': error ' in l]
    for l in errors:
        print(l.replace(ROOT + os.sep, ''))
    print('%s: %s (%d errors)' % (name, 'OK' if proc.returncode == 0 else 'FAILED', len(errors)))
    return proc.returncode == 0, out_dll


if __name__ == '__main__':
    main()
