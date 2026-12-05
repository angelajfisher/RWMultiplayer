#!/usr/bin/env python3
"""Build the two imported 1.7 addons against the installed RimWorld assemblies."""

import argparse
import os
from pathlib import Path
import subprocess


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("addon", choices=("DesyncDiagnostics", "Desynctegrator"))
    args = parser.parse_args()

    root = Path(__file__).resolve().parent
    home = Path.home()
    steam = home / "Library/Application Support/Steam/steamapps/common/RimWorld"
    workshop = home / "Library/Application Support/Steam/steamapps/workshop/content/294100"
    dotnet = Path(os.environ.get("RWM_DOTNET", str(root.parent / "artifacts/tooling/dotnet/dotnet")))
    if not dotnet.is_file():
        dotnet = home / "Projects/rimworld-filth-sync/.tools/dotnet/dotnet"
    if not dotnet.is_file():
        raise SystemExit("Set RWM_DOTNET to a dotnet executable with the C# compiler")
    compilers = sorted((dotnet.parent / "sdk").glob("*/Roslyn/bincore/csc.dll"))
    if not compilers:
        raise SystemExit(f"No C# compiler found beside {dotnet}")

    source = root / args.addon / "Source"
    output = root / args.addon / "1.7/Assemblies" / (args.addon + ".dll")
    output.parent.mkdir(parents=True, exist_ok=True)
    managed = steam / "RimWorld.app/Contents/MacOS"
    references = sorted(managed.glob("*.dll"))
    references.extend((
        workshop / "2009463077/1.7/Assemblies/0Harmony.dll",
        steam / "Mods/Multiplayer/1.7/Assemblies/0MultiplayerAPI.dll",
    ))
    missing = [str(path) for path in references if not path.is_file()]
    if not references or missing:
        raise SystemExit("Missing game references: " + ", ".join(missing or [str(managed)]))
    command = [str(dotnet), str(compilers[-1]), "/nologo", "/target:library",
               "/langversion:latest", "/optimize+", "/deterministic+", "/nostdlib+",
               "/out:" + str(output)]
    command.extend("/reference:" + str(path) for path in references)
    command.extend(str(path) for path in sorted(source.glob("*.cs")))
    subprocess.run(command, check=True)
    print(output)


if __name__ == "__main__":
    main()
