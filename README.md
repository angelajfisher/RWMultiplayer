![banner](https://user-images.githubusercontent.com/49448379/134965756-2a30ffd9-2f6c-43d6-a2a4-584252fc2e4b.png)


The RimWorld Multiplayer mod allows users to play full games of Rimworld cooperatively.

## Links
[Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=2606448745) |
[Website](https://rimworldmultiplayer.com) |
[Discord](https://discord.gg/S4bxXpv) |
[Documentation](https://hackmd.io/@rimworldmultiplayer/docs/)

## This Fork

Not intended as a general-purpose public release, this fork is built to support long-running
multifaction campaigns (each player with their own faction, maps,
ideology, and story settings). It tracks upstream and keeps the same protocol-level architecture,
but adds:

- An experimental port to RimWorld 1.7 (see below), including a managed
  Mac-compatible desync stack tracer and a faster join-point pipeline for the
  hosted-server case.
- [`CustomAddons/`](CustomAddons/README.md) — small mods that fix specific
  multiplayer/multifaction bugs in vanilla and third-party mods (quest
  ownership, ideology followers, performance-optimizer compatibility, and
  more).

If you found this from a web search: this fork is maintained for one
campaign's needs, not as a drop-in replacement for the
[official mod](https://steamcommunity.com/sharedfiles/filedetails/?id=2606448745). That said, if you're running a similiar campaign setup, you may find this useful!

The experimental 1.7 build targets RimWorld **1.7.5028**. Enable Harmony 3 before Core and disable the standalone Prepatcher mod on 1.7. Keep Prepatcher enabled on 1.6. Use the same RimWorld and Multiplayer builds on the host and every client.

When installing a package manually, replace the old Multiplayer folder. This
removes any root-level `Assemblies` or `AssembliesCustom` left from the older
layout. `install_mods.sh` removes those stale root assemblies automatically.

## Development

After pulling changes, build and install this checkout's Multiplayer mod and
all buildable local addons with:

```sh
./install_mods.sh
```

The shell script targets the macOS Steam `RimWorld/Mods` directory by default;
pass `--mods-dir /path/to/Mods` for another install. It builds RimWorld 1.7 Release
assemblies, copies package files and language overrides, and leaves the active
mod list untouched. It does not copy Workshop subscriptions. Restart RimWorld
after updating, and use the same builds on every multiplayer peer. Use
`--no-build` only to reinstall existing build outputs.

Build with the .NET 10 SDK. The default solution build targets RimWorld 1.6. For the 1.7 client, run:

```sh
dotnet build Source/Client/Multiplayer.csproj -c Release -p:RimWorldVersion=1.7
```

The game loads the DLLs from the matching `1.6/` or `1.7/` folder. Deferred Mono stack tracing is unavailable on 1.7. Multiplayer still checks for simulation desyncs.

[Git Releases](https://github.com/rwmt/Multiplayer/releases) |
[Installation](https://hackmd.io/@rimworldmultiplayer/docs/https%3A%2F%2Fhackmd.io%2F%40rimworldmultiplayer%2Fplay%23Installation) |
[Hosting](https://hackmd.io/@rimworldmultiplayer/docs/https%3A%2F%2Fhackmd.io%2F%40rimworldmultiplayer%2Fplay%23Installation#Hosting-and-Joining) |
[FAQ](https://hackmd.io/@rimworldmultiplayer/docs/https%3A%2F%2Fhackmd.io%2F%40rimworldmultiplayer%2Ffaq%23Common-Questions#FAQ) |
[Contributing](https://github.com/rwmt/Multiplayer/blob/master/CONTRIBUTORS.md) |
[DEV Wiki](https://hackmd.io/@rimworldmultiplayer/docs/https%3A%2F%2Fhackmd.io%2F%40rimworldmultiplayer%2Fdev-home)

Please do all pull requests to the [dev](https://github.com/rwmt/Multiplayer/tree/dev) branch.

## Donations

If you’re feeling generous these are people who have contributed greatly to the mod’s development and upkeep.

**[Zetrith](https://patreon.com/zetrith)** - Creator, Core, Support\
**[NotFood](https://ko-fi.com/notfood)** - Core, Mod Compatiblity, Compatibility Commissions\
**[Sokyran](https://ko-fi.com/sokyran)** - Core, Mod Compatiblity, Compatibility Commissions\
[Nebual](https://ko-fi.com/Nebual) - Core\
[Thomas107500](https://ko-fi.com/thomas107500) - Mod Compatiblity\
[Luz](https://ko-fi.com/llavorre) - Support, Admin\
[Mistress Mia](https://ko-fi.com/miaamakiir) - Support, Admin\
[Swept](https://ko-fi.com/swept) - Support, Admin, Website

## Notes
Thanks to Pardeike for making [Harmony](https://github.com/pardeike/Harmony) and RevenantX for creating [LiteNetLib](https://github.com/RevenantX/LiteNetLib)
