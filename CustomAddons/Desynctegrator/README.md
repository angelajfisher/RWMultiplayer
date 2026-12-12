# Desynctegrator

Build the 1.7 assembly from the repository root with `python3 CustomAddons/build_local.py Desynctegrator`. The script uses the installed game assemblies and `artifacts/tooling/dotnet/dotnet` (or `RWM_DOTNET`). The 1.6 assemblies here are the retained 1.5.14 binaries from the original project; this build command only targets 1.7.

Compatibility fixes for RimWorld 1.6 and 1.7 multiplayer, including fixes for What's Today's Menu, Fertile Fields, Romance on the Rim, Nice Bill Tab, Performance Optimizer, Animals Logic, Shoo, and Tech Advancing. Individual patches for optional mods only apply when those mods are present.

Install the same version on every player’s computer and restart RimWorld. Harmony, Multiplayer, and What's Today's Menu are declared dependencies. The package ID is `simone.desynctegrator`. Replace the old package on every player’s computer, enable this package in the mod list, and restart before loading the save.

Version 1.5.17 has no 1.7 wall TV extension: Gameplay Niceties provides that fix. When updating from an older copy, delete `1.7/Assemblies/Desynctegrator.TV.dll`; copying new files over the old folder leaves it behind.

Version 1.5.15 fixes Vanilla Events Expanded deep snow destruction on RimWorld 1.7. The 1.6 assembly is retained from 1.5.14. Both players must replace the old package folder and restart.

## Fixes

- **Meal stacking:** Allows otherwise compatible meals to stack in multiplayer when only their What's Today's Menu names differ. Other stacking rules still apply.
- **Deep snow:** Makes Vanilla Events Expanded add snow to the destroyed deep-snow object's map. Its original `Find.CurrentMap` lookup could choose a different map for each player during multifaction simulation.
- **Terraforming and conduits:** Keeps compatible one-cell power conduits in place under eligible Fertile Fields terraforming blueprints, frames, and temporary buildings. This also applies in single-player; not every terraforming operation or terrain qualifies.
- **Manual weddings:** Synchronizes Romance on the Rim wedding requests with the chosen spot and couple, checking that they are still eligible when the command runs.
- **Diplomatic marriages:** Synchronizes acceptance and rejection, and shows eligibility, selection, and offer-status feedback in the marriage dialog.
- **Romance on the Rim option letters (1.5.20):** Orphan lovers, adoption chance, bond of freedom and kidney trade letters fired their quest signal from the dialog button on the clicking player's game only, so the host never hosted, accepted or refused the guests and the worlds diverged. Each button now sends a synchronized command carrying only the letter ID and button index; the letter, signal and faction come from shared state, and a repeated click finds no active letter and does nothing. Postpone and jump-to-location stay local. Both peers must update and restart. Not yet confirmed in live play.
- **Visual Tweaks effects (1.5.18):** Isolates the RNG used by building-impact, explosion-ripple, shield-ripple and mech-spark effects. These spawn from simulation code only when local settings allow, which desynced peers during explosions. Effects still display. Confirmed working in live play on 2026-12-06.
- **Dubs Bad Hygiene setup (1.5.19):** Map setup scans assembly names to find Dubs Skylight and threw on one peer when a loaded assembly had an unparseable name, skipping water area and grid setup there only. The scan now uses `FullName`. Which assembly has the bad name is unidentified. Confirmed working in live play on 2026-12-06.
- **Lover portraits:** Keeps Romance on the Rim portrait rendering from changing multiplayer simulation randomness.
- **Nice Bill Tab controls:** Synchronizes bill suspension and resumption. It also isolates temporary mechanoid previews from shared IDs and simulation randomness.
- **Performance Optimizer:** Bypasses selected caches and throttles in multiplayer when they could produce different results between players: sunlight, mood, extreme mental-break thresholds, social mode, plant long ticks, and configurable hostility responses. Some of these bypasses can cost performance; single-player optimizations remain active. Mood UI calculations also avoid changing the simulation’s instant-mood cache.
- **Season notifications:** Suppresses multiplayer season-start messages that could allocate shared IDs at different times. Season tracking and other notifications remain active.
- **Tech Advancing notifications:** Suppresses multiplayer tech-level increase letters that could allocate shared IDs at different times. Research and tech-level progression remain active.
- **Shoo warnings:** Keeps dangerous-animal warnings visible without adding them to the shared message history in multiplayer.
- **Animals Logic play:** Handles a play-with-animal target disappearing while its heart effect is being drawn.
- **Random graphics:** Prevents random graphic material selection from advancing multiplayer simulation randomness.
- **LTS wall televisions (1.6 only):** The retained 1.6 TV extension helps pawns find valid viewing positions for wall TVs placed on blocked wall tiles, including supported bed viewing. The TV must still be usable and the viewing position reachable. On 1.7 this fix is in [Gameplay Niceties](../GameplayNiceties/README.md).

These fixes address specific compatibility problems; they do not prevent every possible desync. Some have headless regression coverage but still need confirmation in a live multiplayer game.
