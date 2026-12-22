# Faction map-data mismatch (`[Faction map data]` warning)

Moved out of `AGENTS.md`; follow this when the warning appears in a log.

Each map keeps one set of managers (areas, zones, designations, plans, ...) per
player faction in `MultiplayerMapComp.factionData`, and `SetFaction` points the
map's live fields at one of them. Between ticks and commands the live fields
must be the **local** player's. When they weren't (home area and allowed areas
apparently vanished on the player's own map, 2026-12-05), saves were still
correct and a restart fixed it, so only the live pointers were wrong.
`LocalFactionMapData` (`Source/Client/Factions/LocalFactionMapData.cs`) restores
them each frame and logs a warning. The root cause is **not yet found**. That
check is a safety net, not the fix.

If the `[Faction map data]` warning appears in a log, do this:

1. Read the whole warning. It names which faction owned each live manager, the
   `FactionContext` depth, what context the last switch happened in
   (`tick`/`command`/`interface`/`reload`), and a stack trace of the last
   interface-time switch to another faction (`lastNonLocalInterfaceSet`).
2. Find the code on that stack that pushed a faction without restoring it. The
   usual shapes: `FactionContext.Push` (global only) wrapping a
   `map.PushFaction`/`PopFaction` pair, so the pop restores the map to the
   pushed faction rather than the local one; a `Prefix`/`Postfix` pair where
   the postfix is skipped by an exception (use a `Finalizer`); or a patch whose
   `Finalizer` pops after another mod's prefix aborted before this one pushed.
3. Fix that site so it restores correctly. Keep the check as a backstop.
4. If the warning shows a last switch in `tick` or `command` rather than
   `interface`, the leak is in simulation code and the trace will be empty or
   stale. Add temporary tracing around the suspected pair instead, and keep it
   deterministic (nothing may alter simulation state or RNG).
5. Logs rotate on every game restart. Copy `Player.log` before relaunching.

If the symptom recurs **without** this warning, the diagnosis was wrong
(something other than a swapped manager); don't assume the check covers it.
Remove the per-switch bookkeeping (`RecordSetFaction`) once the cause is fixed.
