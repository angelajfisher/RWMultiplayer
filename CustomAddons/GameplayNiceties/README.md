# Gameplay Niceties 0.4.0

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

All players must enable this addon. These changes require live multiplayer validation.

# Version 0.4.0: spike bars rooms

With ReBuild: Doors and Corners enabled, spike bars use its room-boundary extension without
becoming full cover. A targeted door-support patch also accepts built or planned spike bars beside large doors.
The wall is no longer classified as a fence, which also changes fence-specific
behavior. Without ReBuild or Gerrymon's Fences, the patch does nothing. All players need matching
mods. This has not yet been tested in game or multiplayer.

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
