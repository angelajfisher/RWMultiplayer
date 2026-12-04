# Desynctegrator

Compatibility fixes for RimWorld 1.6 multiplayer, including fixes for What's Today's Menu, Fertile Fields, Romance on the Rim, Nice Bill Tab, Performance Optimizer, Animals Logic, Shoo, and Tech Advancing. Individual patches for optional mods only apply when those mods are present.

Install the same version on every player’s computer and restart RimWorld. Harmony, Multiplayer, and What's Today's Menu are declared dependencies. The mod retains the package ID `simone.menumultiplayerfix`.

## Fixes

- **Meal stacking:** Allows otherwise compatible meals to stack in multiplayer when only their What's Today's Menu names differ. Other stacking rules still apply.
- **Terraforming and conduits:** Keeps compatible one-cell power conduits in place under eligible Fertile Fields terraforming blueprints, frames, and temporary buildings. This also applies in single-player; not every terraforming operation or terrain qualifies.
- **Manual weddings:** Synchronizes Romance on the Rim wedding requests with the chosen spot and couple, checking that they are still eligible when the command runs.
- **Diplomatic marriages:** Synchronizes acceptance and rejection, and shows eligibility, selection, and offer-status feedback in the marriage dialog.
- **Lover portraits:** Keeps Romance on the Rim portrait rendering from changing multiplayer simulation randomness.
- **Nice Bill Tab controls:** Synchronizes bill suspension and resumption. It also isolates temporary mechanoid previews from shared IDs and simulation randomness.
- **Performance Optimizer:** Bypasses selected caches and throttles in multiplayer when they could produce different results between players: sunlight, mood, extreme mental-break thresholds, social mode, plant long ticks, and configurable hostility responses. Some of these bypasses can cost performance; single-player optimizations remain active. Mood UI calculations also avoid changing the simulation’s instant-mood cache.
- **Season notifications:** Suppresses multiplayer season-start messages that could allocate shared IDs at different times. Season tracking and other notifications remain active.
- **Tech Advancing notifications:** Suppresses multiplayer tech-level increase letters that could allocate shared IDs at different times. Research and tech-level progression remain active.
- **Shoo warnings:** Keeps dangerous-animal warnings visible without adding them to the shared message history in multiplayer.
- **Animals Logic play:** Handles a play-with-animal target disappearing while its heart effect is being drawn.
- **Random graphics:** Prevents random graphic material selection from advancing multiplayer simulation randomness.
- **LTS wall televisions:** The included TV extension helps pawns find valid viewing positions for wall TVs placed on blocked wall tiles, including supported bed viewing. The TV must still be usable and the viewing position reachable.

These fixes address specific compatibility problems; they do not prevent every possible desync. Some have headless regression coverage but still need confirmation in a live multiplayer game.
