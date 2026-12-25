# Gameplay Niceties 0.5.3

Home for small gameplay and notification fixes that would exist **even with a single player
faction**, and that carry no RNG or shared-state divergence risk. If the problem is that something
shows or acts on another player faction's things, it belongs in
[`MultifactionCompat/`](../MultifactionCompat/README.md) instead, even when it is display-only. See
`AGENTS.md` for the full placement rules.

Currently:

- **Wall-mounted TVs** (`WallTelevision.cs`): reachable viewing positions, and watching from
  side-facing beds.
- **Spike bars wall** (`1.7/Patches/SpikeBarsRoom.xml`): with ReBuild: Doors and Corners, Gerrymon's Misc Props: Fences spike bars divide rooms while retaining their original partial cover and line of sight. They support large doors but do not support roofs.
- **Rest until healed** (`RestUntilHealed.cs`): the order survives a patient watching from bed.
- **Architect menu** (`ArchitectMenu.cs`, `1.7/Defs/DesignationCategories.xml`):
  mod-made sections go to per-mod sub-tabs under Other. See 0.5.0 below.

All players must enable this addon. These changes require live multiplayer validation.

# Version 0.5.3: Fixtures and loose Decorate items

`Placements` now files the PFS holo glass panel, desktop and mini holo glass, plus the Tabletop Decorations
cash register and TV remote, under Furnish > Fixtures (empty before: it exists for Better Architect's
per-mod patches of mods that are not installed). Items that sat loose in the top-level Decorate tab moved
into its sub-tabs: LTS arches and door frames -> Frames; LTS paths and borders and the picnic blankets ->
Outdoor; the tabletop plant and artificial rose -> Plants; the obsidian figurine -> Art; the PFS tableware
and the Gloomy tea set -> Furnish > Tables; the PFK wooden toys, plushies and teddies (PFK/PKC/Gloomy/PFS) -> Art (the PFK ball stays loose in Decorate).
The Fertile Fields seed packing spot and bench moved from farming to Produce. Gloomy's plain `RGK_window` moved from Walls to Windows (the window-wall and glass-wall items are real walls
and stay). The cushion, bucket, barrel, workmats and the like stay loose (no sub-tab fits).
Verify in game; the layout dump (`architect-menu-layout.txt`) shows where everything landed.

# Version 0.5.2: Gloomy Furniture placement actually applies

The Gloomy Furniture patch removed the `OldStyleFurniture`/`OldStyleDeco` categories but 14 defs
(`RGK_*` tables and chairs, `GL_Bench`, `GL_Small_Shelf`) still pointed at them, logging "Could not
resolve cross-reference" at every startup. Those defs inherit `designationCategory` from abstract
parents (`RGKFurnitureBase`, `RGKTableBase`, ...), so `PatchOperationReplace` on the child's own
element matched nothing (and `success=Always` hid it). Every placement is now a `Remove`
(`success=Always`) of the child's own element followed by an `Add` of the new one, which works whether or
not the element is inherited. Each `Add` also carries `success=Always`, like the original Replace: without it,
one placement for a def that is not installed fails the whole sequence, aborting the patch and logging
"[Gameplay Niceties] Patch operation PatchOperationFindMod(Better Architect Menu) failed". This differs from the Better Architect original, which used Replace.
Needs a game restart to verify the errors are gone and the items sit in Better Architect's tabs.

# Version 0.4.0: spike bars rooms

With ReBuild: Doors and Corners enabled, spike bars use its room-boundary extension without
becoming full cover. A targeted door-support patch also accepts built or planned spike bars beside large doors.
The wall is no longer classified as a fence, which also changes fence-specific
behavior. Without ReBuild or Gerrymon's Fences, the patch does nothing. All players need matching
mods. This has not yet been tested in game or multiplayer.

# Version 0.5.1: feed-patient wording

Assign Animal Food (`nercury.AssignAnimalFood`, Workshop) postfixes vanilla's `WorkGiver_FeedPatient.HasJobOnThing`
for every patient and always words the failure as "the animal's" food policy, so a colonist (seen on a child) was
called an animal in the float menu. A postfix after the mod's rewrites only that exact reason, only for humanlike
patients; feeding behavior is unchanged. No-ops when the mod is absent. Builds clean for 1.7; needs a live check.

# Version 0.5.0: architect menu - mod additions sorted out of the way

The architect menu keeps **exactly** the layout vanilla, the DLCs and Better Architect Menu give it
(its defaults, including its nesting, are never touched). Only buildables sitting in a category that a
*mod* made up, and that Better Architect did not adopt by nesting it, are moved
(`ArchitectMenu.cs`):

- Each such mod gets **its own sub-tab** (`GN_Mod_<packageId>`, named after the mod) nested under the
  new **Other** tab (`GN_Other`, `1.7/Defs/DesignationCategories.xml`).
- A buildable with no identifiable owning mod (or owned by the game/a DLC/Better Architect but filed in
  a mod's category) goes straight into **Other**.
- Mod-made categories this empties are hidden, as is Other if nothing ends up there. Gated tabs
  (research / monolith level) and categories with their own tools are never hidden.
- Members of one dropdown group move together. Better Architect's nesting is reached by reflection, so
  the addon works without it (the sub-tabs then show as plain tabs).
- Runs once in a postfix on `DefGenerator.GenerateImpliedDefs_PreResolve` (after XML patches and
  cross-references, before defs resolve), so the new tabs get hashes and designators like any other
  category and Ideology's dynamic designators see the final layout. It depends only on the loaded
  defs, so peers with the same mod list get the same menu.
- The load log lists the sub-tabs with counts and the first 60 defNames directly in Other. Promoting
  a buildable to a proper home is the next step, one mod at a time.
- `About.xml` loads after the base game, DLCs, Better Architect Menu and every active mod that adds
  buildables (regenerate that list when the mod list changes; the code does not depend on order).

- **Storage tabs merged.** Better Architect relabels its storage parent "Store"; if another top-level tab
  is also labelled store/storage, its sub-tabs and buildables are folded into Better Architect's and it
  is hidden (logged as `merged storage tab ...`). The load log also prints the final tab tree
  (`Architect menu tree`), so any remaining oddity can be traced to a defName.
- **Gloomy Furniture** (`1.7/Patches/GloomyFurnitureArchitect.xml`): Better Architect ships a complete
  per-item placement patch for Gloomy Furniture but only loads it for the package id
  `gloomy.furniture.continued.fix`; this install runs it as `Solaris.FurnitureBase`, so it never applied
  and the items fell into the mod-made OldStyle* tabs (then into the "GloomyFurniture" sub-tab here).
  The patch is copied from it (placements rewritten as Remove+Add, see 0.5.2) and applied when "Better Architect Menu" and "GloomyFurniture" are both
  active (matched by name), placing every item in Better Architect's own categories and removing the
  OldStyle* ones. Retire it if Better Architect starts matching this package id. It is the same shape
  of fix as an `UpstreamCompatBridge` entry (a stale package id upstream); it lives here because it is
  part of the architect-menu work, and can move there if you prefer.

- **One-by-one placements** (`Placements` in `ArchitectMenu.cs`): defName -> category. Currently
  `RFF_ExcavationPit` (Fertile Fields) -> Refine (`Ferny_ProcessingProduction`). Add a line per decision.
- **Only floor tiles in Floors** (`NotAFloor`): any non-terrain buildable (a rug or carpet that is a building)
  filed under Floors, or a tab nested in Floors, from any *mod* (the game's and DLCs' own, like Ideology's slabs, are left as Better Architect has them), moves to Rugs (Decorate if it does not look
  like a rug). Logged as `non-terrain items taken out of Floors`.
- **Material floors, no catch-all in Storage** (`MaterialFloor`, `NoCatchAllTab`): terrain filed directly
  under Floors that costs stone blocks goes to Floors > Stone, terrain that costs wood (a woody stuff such
  as logs) goes to Floors > Wood, cloth or another fabric goes to Carpet, a metal goes to Metal unless its
  label contains "tile" (those stay in the main Floors tab), and a label containing "vinyl" goes to Clean (any mod); anything filed directly in Storage
  goes to General (Environment keeps its own "other" for unknowns; the Dubs air-con units, freezer and pipes are
  placed in Cooling by name). `Placements` also now holds
  the drug cabinets (Medical), adaptive clothing rack (Gear), corpse dump spot (General), medical animal bed
  (Animal bedding), chicken nest (Husbandry), fencepost lights (Lighting), atmospheric heater (Heating) and
  styling station (Culture).
- **Self-sorting furniture** (`FurniturePlacement`): Better Architect's rule for [LTS] Furnishing left tables
  and bedside furniture under Seating/Tables. For all of that mod, and for anything from any mod that Better
  Architect filed under Seating or Tables, the rules are: a bed -> Bedroom (animal bed -> Animal bedding, LTS
  only); a facility that beds link to (read from the beds' own `linkableFacilities`, so it names no mod:
  bedside tables, dressers) -> Bedroom even with an eating surface; LTS sittable -> Seating; LTS eating
  surface that is not a bed facility -> Tables. Anything else stays where Better Architect put it.
- **Temporary layout dump** (`DumpLayout`, default on): every game load writes
  `architect-menu-layout.txt` (in the RimWorld save-data folder; **remove once the layout is settled**) with every tab, its sub-tabs, the mod
  that defined each tab and each buildable, and which tabs are hidden. Set `DumpLayout` to false to stop.

An earlier draft of 0.5.0 re-homed everything by function; it fought Better Architect's own structure
(empty parent tabs, a duplicate recreation tab, Electricity moved to the top) and was dropped.

Status: builds clean for 1.7. **Not yet seen in a live game.**

# Version 0.3.1: Triumphant Research popup fix moved out

The Triumphant Research popup filtering (0.3.0) is about which faction sees something, so it now
lives in `MultifactionCompat/` (`ResearchPopupPatch.cs`). Behavior is unchanged. This addon no longer
references Triumphant Research.

# Version 0.3.0: Triumphant Research popup faction filtering (since moved to MultifactionCompat)

The popup and its sound appeared for every player whichever faction finished the research. They now
appear only for the researching faction; the mod's changes to shared letters and dialogs still run
identically on every client. Superseded by 0.3.1.

# Version 0.2.0: bed viewing and rest-until-healed

- Wall TV, from bed: only a bed with the same rotation as the TV screen (facing the opposite way to
  the viewer) is rejected. Side-facing beds now qualify. Viewing area, line of sight and room rules
  are unchanged. Other TVs keep vanilla's rule.
- `RestUntilHealed.cs`: vanilla drops "rest until healed" when a patient starts watching from bed.
  The flag now carries to the watch job, and the rest order is queued again when watching ends.
  Applies to watch-from-bed buildings, not to reading or meditating in bed. Interruptions and queued
  player orders are left alone.

# Version 0.1.0: wall-mounted TV reachability

`WallTelevision.cs`: vanilla's `JoyGiver_WatchBuilding`/`JoyGiver_InteractBuilding` reachability check
doesn't handle wall-mounted furniture well, so pawns can fail to path to or select a wall-mounted TV
(e.g. the `[LTS]Furnishing` Workshop mod's `LTS_WallTelevision`) even when a reachable one exists.
This is a structural gap in the vanilla job-giver, not a bug either RimWorld or `[LTS]Furnishing` is
expected to fix upstream, so it stays here as a permanent fix. TV/chair selection is sorted by distance
then a stable thing ID, specifically to avoid introducing client-dependent choice or RNG consumption
that could desync a shared job assignment.

Desynctegrator's retained 1.6 build still has its own wall-TV extension; on 1.7 this addon provides it.
