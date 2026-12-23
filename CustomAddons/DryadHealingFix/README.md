# Dryad Healing Defaults 0.1.1

A **standalone** addon for RimWorld 1.6 and 1.7. It is deliberately independent of the other custom
addons and of Multiplayer: it is useful in any game, including single-player, and it does not require
Multiplayer or any faction addon. Keep it that way (no dependency on, or code shared with, the other
addons). Requires Harmony and Ideology (for dryads). When Multiplayer is also installed, load it
after Multiplayer and Multiplayer Compatibility; every player needs the same addon.

New dryads default to creating healing pods. Existing dryads are enabled once on first loading with
the addon. A saved migration flag preserves later manual choices, including choosing false. Vanilla
mind-state resets no longer erase the preference. The existing Multiplayer synchronization for the
vanilla toggle is retained. No per-tick scan, sampling, or stack tracing is added.

**0.1.1:** vanilla `CompDryadHealingPod` also cleared the preference when a dryad finished healing
(`Complete`) and whenever a pod released its occupant (`PostDeSpawn`), so the option reset to false
after every emergence. Both are now patched (prefix snapshots each occupant's choice, finalizer
restores it), so the choice, default true or a manual false, survives emerging. Not yet validated in a
live game.

## Install and build

Build it with the command in `AGENTS.md` ("Build and validate") using
`CustomAddons/DryadHealingFix/Source/DryadHealingFix.csproj` and `-p:RimWorldVersion=1.7`, then copy
`1.7/Assemblies/DryadHealingFix.dll`, `About/About.xml` and this README into
`RimWorld/Mods/DryadHealingFix` and restart. The release package is built by
`.github/workflows/dryad-healing-defaults.yml`.
