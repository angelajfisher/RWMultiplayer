#!/usr/bin/env python3
"""Compile against installed RimWorld/Mono assemblies without NuGet or Steam changes."""
import os, pathlib, shutil, subprocess
root = pathlib.Path(__file__).resolve().parent
home = pathlib.Path.home()
managed = home / 'Library/Application Support/Steam/steamapps/common/RimWorld/RimWorldMac.app/Contents/Resources/Data/Managed'
harmony = home / 'Library/Application Support/Steam/steamapps/workshop/content/294100/2009463077/1.6/Assemblies/0Harmony.dll'
dotnet = pathlib.Path(os.environ.get('DOTNET', root.parent / 'artifacts/tooling/dotnet/dotnet'))
if not dotnet.is_file():
    found = shutil.which('dotnet')
    if not found:
        raise SystemExit('Set DOTNET to a dotnet executable with an installed SDK.')
    dotnet = pathlib.Path(found).resolve()
compilers = sorted((dotnet.parent / 'sdk').glob('*/Roslyn/bincore/csc.dll'))
if not compilers:
    raise SystemExit(f'No C# compiler found under {dotnet.parent / "sdk"}.')
csc = compilers[-1]
refs = ['netstandard.dll', 'mscorlib.dll', 'System.dll', 'System.Core.dll', 'Assembly-CSharp.dll', 'UnityEngine.CoreModule.dll', 'UnityEngine.IMGUIModule.dll', 'UnityEngine.TextRenderingModule.dll']
cmd = [str(dotnet), str(csc), '/nologo', '/target:library', '/langversion:latest', '/optimize+', '/deterministic+', '/nostdlib+', '/out:' + str(root / 'Assemblies/MenuMultiplayerFix.dll')]
cmd += ['/reference:' + str(managed / n) for n in refs]
cmd += ['/reference:' + str(harmony), '/reference:' + str(home / 'Library/Application Support/Steam/steamapps/workshop/content/294100/2606448745/1.6/Assemblies/0MultiplayerAPI.dll'), *[str(p) for p in (root / 'Source').glob('*.cs')]]
subprocess.run(cmd, check=True)
