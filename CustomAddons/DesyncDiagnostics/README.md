# Desync Diagnostics 0.18.13 (RimWorld 1.7)

For when to use this addon, and how to add, update and retire probes, see
[`docs/desync-investigation.md`](../../docs/desync-investigation.md). This README is the per-version
changelog.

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

Version 0.18.13 adds `AnimalWander-*.tsv` for animal wander destination
selection: actual candidate cells and validation results in order, selected cell,
inputs and RNG states. It observes existing calls only. It retains 8,192 selections,
limits capture to 128 per game tick and 16,384 detail characters per selection,
and reports skips, omissions, evictions and errors. Candidates rejected before
validation, fallback checks and mod overrides may be absent. Build validation completed; live
validation is pending. Both peers must update and restart. After a desync collect
both peers’ `AnimalWander` and `Events` journals and the newest desync ZIP.

Version 0.18.12 adds bounded movement observations for all spawned moving pawns.
`PathProgress-*.tsv` records cell transitions, path changes, near-boundary movement,
and deterministic samples with path nodes, progress and existing movement-cost
results. `PathCheckpoints-*.tsv` records moving pawns after finalization, at the
first eligible simulation tick and at host join points. `MovementInputs-*.tsv`
records existing speed, stat, capacity, weather and lighting calls and raw pain,
Moving and Consciousness cache values. It does not recalculate or clear caches.
Path progress retains 131,072 rows and movement inputs 65,536, each limited to
256 rows per tick. Path checkpoints retain 8,192 rows and cover at most 1,024
moving pawns per map. Headers report skipped, evicted, truncated and failed reads.
These probes add overhead; overridden methods, asynchronous pathfinding and bounds
can leave gaps. Build validation is complete; live multiplayer validation and
overhead measurement are pending. Both peers must update and fully restart. Collect
both peers’ `PathProgress`, `PathCheckpoints`, `MovementInputs`, `WorkSelection`,
`BookSelection` and `Events` journals together with the newest desync ZIP.

Version 0.18.11 adds `WorkSelection-*.tsv` for all pawns. It records actual
work-priority results, work givers considered and their usability results, existing
scanner candidate checks in their observed order, selected jobs and targets, and
RNG state. It never reruns the checks. Candidates filtered before the scanner
validator, cell scans, non-work think nodes and mod overrides bypassing these hooks
are not fully captured. It retains 8,192 rows, limits output to 512 rows per tick
and 16,384 detail characters per selection, and reports omissions, evictions,
skips and errors. Build and isolated hook validation are complete; live multiplayer
validation and overhead measurement are pending. Both peers must update and restart.
After a desync, collect the newest ZIP and both peers’ `WorkSelection-*.tsv`,
`BookSelection-*.tsv`, `ReadingPawnTicks-*.tsv` and `Events-*.tsv`.

Version 0.18.10 adds `BookSelection-*.tsv`, recording every reader’s actual
book eligibility checks and outcome checks in their original order, the selected
book, and the random state before and after selection. It observes existing calls
only; it does not rerun eligibility checks or change selection. Each row is limited
to 32,768 detail characters, with omitted entries reported; the ring retains
4,096 selections and reports evictions and errors. An empty or incomplete check
list can also mean a hook was bypassed by another patch or inlining. Build validation
is complete; live multiplayer validation and overhead measurement are pending.
Both peers must update and restart. After a desync, collect the newest ZIP and both
peers’ `BookSelection-*.tsv`, `ReadingPawnTicks-*.tsv` and `Events-*.tsv`.

Version 0.18.9 removes the temporary pain, capacity, movement-input and path-progress
journals used to investigate a suspected VEF load-cache mismatch. The general event
journal and other targeted investigations remain. The corresponding compatibility
fix is in UpstreamCompatBridge and still needs a live multiplayer test.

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
