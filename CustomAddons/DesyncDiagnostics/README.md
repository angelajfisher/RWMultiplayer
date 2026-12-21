# Desync Diagnostics 0.18.8 (RimWorld 1.7)

Read-only desync tracing. It provides observations, not a gameplay fix. Install
the same version on both peers and restart. The package ID and assembly are
`simone.desyncdiagnostics` and `DesyncDiagnostics.dll`.

Build the 1.7 assembly from the repository root with
`python3 CustomAddons/build_local.py DesyncDiagnostics`. The script uses the
installed game assemblies and `artifacts/tooling/dotnet/dotnet` (or `RWM_DOTNET`)
and writes `1.7/Assemblies/DesyncDiagnostics.dll` here.

## What it records

- **`Events-*.tsv`**: a 262,144-row in-memory ring written to
  `~/Library/Application Support/RimWorld/DesyncDiagnostics/` when a desync
  window opens (joiner) or the host creates a join point (the host never opens a
  desync window, so its checkpoint is the only way to get its journal). Rows:
  - `thing.rng`: every `Thing.DoTick`, on any map, that advanced the shared RNG,
    with before/after RNG state, thing, position and job.
  - `rng.phase` / `rng.manager`: `Map.MapPostTick` begin/end and the
    `GasGrid.Tick` / `PowerNetManager.PowerNetsTick` stages inside it.
  - `game.finalize` / `joinpoint.begin`: reload and join-point boundaries.
- **`GasState-*.tsv`**: every nonzero gas cell at dump time.

Headers report captured/retained/evicted row counts and probe errors. All reads
are local-only and never touch simulation state or RNG; the cost is CPU, memory
and dump I/O.

## Comparing captures

`compare_events.py` compares the `Events-*.tsv` output. Give it one file per
peer, or a directory to select its newest event dump. It compares event order
within overlapping interior ticks (the first and last retained ticks may be
partial and are excluded) and ignores sequence numbers and localized display
names. The parser treats quotes literally, matching the writer.

## Targeted journals

Version 0.18.8 extends the capacity timeline to Consciousness and RimWorld's
pain cache for all pawns. It records the raw pain cache before and after the
game's own reads, calculations and invalidations; observed vanilla base/injury
pain contributions, gene pain results and trait pain data; and Moving and
Consciousness cache values at checkpoints. It records only calls the game makes,
never recomputes pain, and never clears or changes any game cache. Modded
hediff overrides that bypass the vanilla getters may not appear individually.

The shared capacity timeline retains its first 4,096 and newest 65,536 rows;
it limits output to 2,048 rows per tick, or 16,384 while loading. Stack traces
are sampled and local-only; headers show skipped, evicted and sampled counts.
Observations before the multiplayer session exists or on workers outside loading
can be missing. The Release build and headless hook checks passed; live
validation and overhead measurement are pending. Both peers must update and
fully restart. After the next desync, collect the newest ZIP and both peers'
`CapacityTimeline-*.tsv`, `CapacityCheckpoints-*.tsv`, `MovementInputs-*.tsv`,
`PathProgress-*.tsv`, `PathCheckpoints-*.tsv` and `Events-*.tsv` files.


Version 0.18.7 adds `CapacityTimeline-*.tsv` and `CapacityCheckpoints-*.tsv`
for the Moving capacity of all pawns. The timeline records first or changed
cache reads, invalidations, clears, existing Moving calculations, nested
capacity results and existing body-part efficiency results. Rows identify the
pawn, map, thread, reload generation, interface/simulation/command and loading
context; calculation and invalidation rows include raw hediff severity, age and
body-part information. It does not request a capacity, invalidate a cache, or
recalculate any health value. The separate checkpoint journal records the raw
Moving cache for up to 1,024 spawned pawns per map at finalization, the first
eligible simulation tick, and host join points; it reports truncation.

The timeline retains the first 4,096 and newest 65,536 rows; version 0.18.8
uses limits of 2,048 rows per tick, or 16,384 during loading. Checkpoints retain 8,192 rows.
Headers report evictions, skipped rows, errors and stack sampling. Stacks are
local diagnostic context only: JIT, Harmony, thread IDs and reload generation
can differ between peers and must not be used for cross-peer desync checks.
Capture starts when a multiplayer session exists and can miss earlier load calls;
it can also miss calls outside the simulation thread unless the game is loading,
and the first simulation checkpoint can occur after earlier loading activity.
Build and headless hook validation are complete; live validation and overhead
measurement are pending. Both peers must update and restart. After a desync,
collect the newest ZIP and both peers' `CapacityTimeline-*.tsv`,
`CapacityCheckpoints-*.tsv`, `MovementInputs-*.tsv`, `PathProgress-*.tsv`,
`PathCheckpoints-*.tsv` and `Events-*.tsv` files.


Version 0.18.6 adds `MovementInputs-*.tsv`, recording the results of existing
movement-speed, relevant stat/capacity, light/sky, roof and weather calls made during
pawn pathing. Rows include the returned ticks-per-move, stat cache entry and
staleness argument, capacity cache status and values, raw hediff severities,
observed ground/sky/accumulated glow,
health state, carried thing and existing stat-part transformations. It observes
existing calls only: it does not
invoke stat or capacity evaluation itself. Base-method hooks may miss a mod's override, and stat-part hook failures are
reported, and absent roof/weather entries mean those calls were not observed,
not necessarily that a pawn was unroofed or weather was clear.

The ring retains 65,536 rows, with at most 256 rows per tick, 64 hediffs per
pawn and 12,000 characters of detail per row. Headers report evictions, skipped
rows, detail truncation and diagnostic errors. Post-load finalization now also
queues a checkpoint on the first eligible simulation `TickList.Tick`; its
`checkpoint.firstSimulationTick` label identifies that later timing. Earlier
finalization and host join-point checkpoints are retained where available.
The capture adds diagnostic CPU and memory overhead; Release build and headless
hook validation are complete, but performance and live multiplayer validation
remain pending. Both peers must update and fully restart. After the next desync,
collect the newest ZIP plus both peers' `MovementInputs-*.tsv`,
`PathProgress-*.tsv`, `PathCheckpoints-*.tsv` and `Events-*.tsv` files.


Version 0.18.5 adds `PathProgress-*.tsv` and `PathCheckpoints-*.tsv` for
moving pawns on all maps. Path progress records cell transitions, path/request
changes, movement near a cell boundary, and a deterministic one-in-eight tick
sample per pawn. Rows include positions, destination, movement costs (both
round-trip text and float bits), job, path/request flags and the next path
nodes after the call. Existing movement-cost results are observed only when
the game calls them; no movement or pathfinding check is rerun. Post-load and
host join-point checkpoints record up to 1,024 moving pawns per map, including
the path state. The progress ring retains 131,072 rows, limited to 256 per tick;
the separate checkpoint ring retains 8,192 rows. Headers report skipped,
evicted and error counts; checkpoint summaries report truncation. A missed
sample, truncated ring, path restored asynchronously or a checkpoint that
predates snapshot completion may hide the first divergence. Captures are
local-only; build validation completed and live multiplayer validation is pending.
Collect both peers’ `PathProgress-*.tsv`, `PathCheckpoints-*.tsv` and
`Events-*.tsv` together with the newest desync ZIP.


Version 0.18.4 removes the recovery and message-ID probes after the recovery
notification fix. It retains cleaning checks for any pawn and work selection
for all mechanoids while the separate cleaning mismatch remains unconfirmed.
The `Cleaning-*.tsv` journal includes pawn IDs, candidate results and job
target queues. Post-load and host join-point checkpoints capture the first 512
home-area filth entries per map and the next job ID, with truncation reported.
Cleaning work rows have a deterministic 256-per-tick limit; all rows use a
32,768-row ring; headers report skipped, captured, evicted and error counts.

Reading and construction journals likewise cover relevant workers generally,
without campaign-specific entity IDs. Construction recording is limited to
256 attempts per tick; its checkpoint includes up to 256 blueprints and steel
stacks per map, with truncation reported. All probes record existing calls; they
do not rerun work checks. These diagnostics add overhead and can miss events
when limits are reached. Install the same build on both peers and restart.
After a desync, collect the newest ZIP and both peers’ matching
`Cleaning-*.tsv` and `Events-*.tsv` files. Build validation completed;
live multiplayer validation is pending.

## History

### 0.18.0
Removed every probe whose desync is fixed or whose hooks were already disabled:
- Projectile spawn/launch/flight/impact probe and its
  `ProjectileEvents`/`ProjectileState` files (fixed: pawn `DrawPos.y` differed
  between peers at launch, see the combat desync fix).
- RealDining food-cache probe and its `RealDiningEvents`/`RealDiningCache` files.
- The snow-grid, environment RNG, gas diffusion, animal and DoBill job probes
  (disabled since 0.16.9, the #685 snow-grid split) and their
  `SnowSnapshots`/`SnowBytes`/`SnowLoadEvents`/`SnowPatches` files.

The `Events-*.tsv` columns shrank to `seq map tick event pawn name job x z
randBefore randAfter detail`; `compare_events.py` only needs
`seq map tick event randBefore randAfter` and is unaffected. Build validation is
complete; not yet tested in a live session.

Earlier versions (0.16.x) added the probes removed above; see git history
before this version for their notes.
