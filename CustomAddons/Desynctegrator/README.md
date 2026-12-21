# Desynctegrator

Build the 1.7 assembly from the repository root with `python3 CustomAddons/build_local.py Desynctegrator`. The script uses the installed game assemblies and `artifacts/tooling/dotnet/dotnet` (or `RWM_DOTNET`). The 1.6 assemblies here are the retained 1.5.14 binaries from the original project; this build command only targets 1.7.

Compatibility fixes for RimWorld 1.6 and 1.7 multiplayer, including fixes for What's Today's Menu, Fertile Fields, Nice Bill Tab, Visual Tweaks, Dubs Bad Hygiene, Vanilla Events Expanded, Shoo, and Tech Advancing. Individual patches for optional mods only apply when those mods are present.

Install the same version on every player’s computer and restart RimWorld. Harmony, Multiplayer, and What's Today's Menu are declared dependencies. The package ID is `simone.desynctegrator`. Replace the old package on every player’s computer, enable this package in the mod list, and restart before loading the save.

Version 1.5.17 has no 1.7 wall TV extension: Gameplay Niceties provides that fix. When updating from an older copy, delete `1.7/Assemblies/Desynctegrator.TV.dll`; copying new files over the old folder leaves it behind.


## Fixes

- **Dubs Bad Hygiene bathroom wandering:** In multiplayer, the mod's wander postfix reads RimWorld's `Room.Role` property so dirty room roles are recalculated before it decides whether a cell is a bathroom. This addresses the null cached role seen after a join-point reload. Build completed with no errors; live multiplayer validation pending. It still relies on both peers calculating the same room role from their room state.
- **Do Something for Idle thinking bubbles:** Isolates random draws made while creating the locally visible thinking bubble in multiplayer. Build completed with no errors; live multiplayer validation pending.
- **Meal stacking:** Allows otherwise compatible meals to stack in multiplayer when only their What's Today's Menu names differ. Other stacking rules still apply.
- **Deep snow:** Makes Vanilla Events Expanded add snow to the destroyed deep-snow object's map. Its original `Find.CurrentMap` lookup could choose a different map for each player during multifaction simulation.
- **Terraforming and conduits:** Keeps compatible one-cell power conduits in place under eligible Fertile Fields terraforming blueprints, frames, and temporary buildings. This also applies in single-player; not every terraforming operation or terrain qualifies.
- **Visual Tweaks effects (1.5.18):** Isolates the RNG used by building-impact, explosion-ripple, shield-ripple and mech-spark effects. These spawn from simulation code only when local settings allow, which desynced peers during explosions. Effects still display. Confirmed working in live play on 2026-12-06.
- **Dubs Bad Hygiene setup (1.5.19):** Map setup scans assembly names to find Dubs Skylight and threw on one peer when a loaded assembly had an unparseable name, skipping water area and grid setup there only. The scan now uses `FullName`. Which assembly has the bad name is unidentified. Confirmed working in live play on 2026-12-06.
- **Tucked Furniture (1.7 only):** Its gizmos and adjustment window changed offsets, shrink, mirroring and the untuck preference, and then rebuilt the furniture's path-cost footprint, only on the player who clicked. Those actions (offset/altitude/shrink steps, reset, mirror, graphic mirror, untuck-when-used, copy/paste) are now Multiplayer sync commands. Shrink, reset and paste carry the sender's 2D/3D view and clipboard, which are per-player. Its mod settings (maximum offsets, zero-path-cost offsets, auto-tuck chairs, untuck defaults, keep-path-cost, non-minifiable and experimental realtime furniture) also fed path costs per machine. They are now host-authoritative: a game component saves them in the world, every player's Tucked Furniture settings use those values during a multiplayer session, and settings the host edits are sent to everyone and re-clamp furniture and rebuild path costs at the same tick. Display-only options (adjustment window, path-cost bar) stay per player. A non-host who edits the settings sees a message that the host's values apply. Their own values return in single-player. Build completed with no errors; live multiplayer validation pending. Not covered: Tucked Furniture's gravship rotation hook runs from the gravship landing code and is left to that code's own synchronization.
- **Nice Bill Tab controls:** Synchronizes bill suspension and resumption. It also isolates temporary mechanoid previews from shared IDs and simulation randomness.
- **Performance Optimizer:** the bypasses of its sunlight, mood, mental-break threshold, social-mode, plant long-tick and hostility-response caches moved to [Performance Optimizer Multiplayer Compatibility](../PerformanceOptimizerMultiplayerFix/README.md) 0.3.0. The retained 1.6 binaries here still contain them; the 1.7 build does not, so update both addons together.
- **Season notifications:** Suppresses multiplayer season-start messages that could allocate shared IDs at different times. Season tracking and other notifications remain active.
- **Tech Advancing notifications:** Suppresses multiplayer tech-level increase letters that could allocate shared IDs at different times. Research and tech-level progression remain active.
- **Shoo warnings:** Keeps dangerous-animal warnings visible without adding them to the shared message history in multiplayer.
- **Animals Logic play:** moved to [Upstream Compat Bridge](../UpstreamCompatBridge/README.md) (`AnimalPlayNullPatch`); it is expected to resolve once Animals Logic ships a fix.
- **Random graphics:** Prevents random graphic material selection from advancing multiplayer simulation randomness.
- **LTS wall televisions (1.6 only):** The retained 1.6 TV extension helps pawns find valid viewing positions for wall TVs placed on blocked wall tiles, including supported bed viewing. The TV must still be usable and the viewing position reachable. On 1.7 this fix is in [Gameplay Niceties](../GameplayNiceties/README.md).

What belongs here: desync fixes for a specific campaign mod (shared IDs, RNG, per-peer state) that are not about Performance Optimizer (those go to `PerformanceOptimizerMultiplayerFix/`), not tied to an upstream update (`UpstreamCompatBridge/`) and not about which faction owns something (`MultifactionCompat/`).

These fixes address specific compatibility problems; they do not prevent every possible desync. Some have headless regression coverage but still need confirmation in a live multiplayer game.
