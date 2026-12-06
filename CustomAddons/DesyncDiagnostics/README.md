# Desync Diagnostics 0.16.13 (RimWorld 1.7)

## Version 0.16.13

The host never opens a desync window, so until now only the joiner wrote
`Events-*.tsv` and `ProjectileEvents-*.tsv`, and the first diverging event could
not be compared against the host's own journal. The host's join-point checkpoint
(which follows a desync) now also writes both journals. They are not cleared
at join points, so the checkpoint still holds the desync-time ticks. Flight
rows in `ProjectileEvents` now record the tick `delta` passed to
`Projectile.TickInterval`. Launch rows add `startTicks`, `speed`,
`ticksToImpact` and the used/intended target's cell and `DrawPos`. These test
whether a bullet impacting one tick earlier on one peer comes from a different
flight time or tick step, and whether the target's draw position differs
between peers. All reads are local-only. Untested in a live desync as of this
version.

## Version 0.16.12

For the recurring combat desync, the probe now keeps bounded, continuous
all-map `Thing.DoTick` RNG attribution and map-phase rows across game reloads.
Each dump includes `GasState-*.tsv` again. `ProjectileEvents-*.tsv` records every
projectile spawn, launch, flight tick (including ticks without RNG), collision
check and result, impact, and destruction. It includes origin/destination,
remaining flight ticks, RNG state, map tick, launcher and target details,
cell contents at collision, and the launch origin's offset from its launcher's
map position. For pawns, it also reads the existing visual jitter and lean
offsets without creating a drawer. `ProjectileState-*.tsv` lists every active
projectile at dump time. `game.finalize` and `load.projectile` rows preserve
join-point reload boundaries. The all-map RNG ring holds 262,144 rows and the
projectile ring holds 131,072; headers report evictions and probe errors.
The probes only read state and can add CPU,
memory and dump I/O overhead during combat. Both peers need this version and
a restart, then the newest desync ZIP and matching diagnostics TSVs from both
peers. Build validation is complete; live capture is pending.
Host join points write compact projectile/gas/cache checkpoints before saving;
the full event rings are written only at desync, so checkpoint I/O does not
delay the snapshot upload with a large event journal.

## Version 0.16.11

When RealDining is installed, a read-only optional probe records food-scoring
cache misses that insert a value or advance RNG, and food jobs returned by
`JobGiver_DropUnusedInventory`, `JobGiver_PackFood`, and `JobGiver_GetFood`.
The bounded `RealDiningEvents-*.tsv` journal includes map, tick, pawn, food,
cache counts, RNG states, job and target; `interface` marks UI calls. Each
desync or host join-point dump also writes the sorted static
`foodClassRandomVal` contents to `RealDiningCache-*.tsv`. Compare both peers'
files from the same capture to test whether cache contents and first-miss RNG
draws differ. The probe does not change food choices, cache contents or RNG.
`game.finalize` rows mark game initialization and join-point reloads without
discarding earlier RealDining events.
The optional hooks log installation failures without disabling the main probe.
Build validation is complete; live multiplayer capture is still needed.

## Version 0.16.10

Map phase and manager-stage markers now stop with the map 1, first-300-tick
`Thing.DoTick` capture. Other active probes may still fill the shared ring and
evict older rows. `compare_events.py` compares the current named-column
`Events-*.tsv` output. Give it one file per peer, or a directory to select its
newest event dump. It compares event order within overlapping interior ticks;
the first and last retained ticks may be partial and are excluded. Sequence
numbers, local managed call stacks and localized display names are ignored.
The parser treats quotes literally, matching the trace writer. `compare.py` remains for
legacy pawn-span captures only. Live multiplayer validation is still needed.

Version 0.16.9 adds map 1 `Thing.DoTick` RNG attribution for the first 300 ticks and disables the resolved probes. The source is copied from the original local project; the earlier investigation notes below describe the retained snow and environment tracing.

Build the 1.7 assembly from the repository root with `python3 CustomAddons/build_local.py DesyncDiagnostics`. The script uses the installed game assemblies and `artifacts/tooling/dotnet/dotnet` (or `RWM_DOTNET`). It writes `1.7/Assemblies/DesyncDiagnostics.dll` here.

This build investigates the repeatable #685 snow-grid split. It retains the environment RNG, gas, animal, job and DoBill diagnostics from 0.16.7. It also captures each snow grid before save, after decoding on load, before and after map finalization, and when a desync or host join point triggers a dump. It records a checksum of the raw serialized `depthGrid` bytes. Each actual `SnowGrid.AddDepth` or `SetDepth` change during multiplayer is journaled with cell, old/new depth, argument, RNG state and caller path. Snow changes from grid decoding through map finalization are kept in a separate load journal so the regular event reset cannot discard them. The trace distinguishes a bad join-point byte stream, a load-time mutation, and a later simulation mutation. It does not change game state.

A 65,536-row in-memory ring writes `RimWorld/DesyncDiagnostics/Events-*.tsv` only when a desync window opens or the host creates a join point. `SnowSnapshots-*.tsv` contains the full nonzero snow grid at each checkpoint (omitted cells are zero); `SnowBytes-*.tsv` contains raw byte checksums; `SnowLoadEvents-*.tsv` contains load-time changes and caller paths; `SnowPatches-*.txt` lists patch owners. Existing gas and environment files are also written. Compare snapshots by phase, map and hash, then locate differing cells and their earliest mutation rows.

Install the same version on both peers and restart. The package ID and assembly are `simone.desyncdiagnostics` and `DesyncDiagnostics.dll`. This mod provides observations, not a gameplay fix. Version 0.16.7 confirmed that the host had snow depth 1 and the client had 0 at Dipper cell (125,173); 0.16.8 tracks when that difference first appears. The startup log reports whether the optional snow hooks installed. Capturing every environment cell and changed snow cell has CPU and memory overhead; use this build for the reproduction and remove it after diagnosis.
