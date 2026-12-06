# Version 0.2.0: bed viewing and rest-until-healed

- Wall TV, from bed: only a bed with the same rotation as the TV screen (facing
  the opposite way to the viewer) is rejected. Side-facing beds now qualify.
  Viewing area, line of sight and room rules are unchanged. Other TVs keep
  vanilla's rule.
- `RestUntilHealed.cs`: vanilla drops "rest until healed" when a patient starts
  watching from bed. The flag now carries to the watch job, and the rest order is
  queued again when watching ends. Applies to watch-from-bed buildings, not to
  reading or meditating in bed. Interruptions and queued player orders are left
  alone.

Builds clean for 1.7; needs live multiplayer validation. All players need the
same DLL.

# Version 0.1.0: wall-mounted TV reachability

Home for small gameplay/notification-behavior fixes for multiplayer that
aren't performance-related, desync-prevention, or faction-scoping on their
own - things that previously had no clean home and ended up misfiled in
mods named for a different purpose.

`WallTelevision.cs`: vanilla's `JoyGiver_WatchBuilding`/
`JoyGiver_InteractBuilding` reachability check doesn't handle wall-mounted
furniture well, so pawns can fail to path to or select a wall-mounted TV
(e.g. the `[LTS]Furnishing` Workshop mod's `LTS_WallTelevision`) even when a
reachable one exists. This is a structural gap in the vanilla job-giver, not
a bug either RimWorld or `[LTS]Furnishing` is expected to fix upstream, so it
stays here as a permanent fix. TV/chair selection is sorted by distance then
a stable thing ID, specifically to avoid introducing client-dependent choice
or RNG consumption that could desync a shared job assignment.

Needs live multiplayer validation.
