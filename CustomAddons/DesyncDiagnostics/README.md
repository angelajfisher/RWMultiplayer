# Desync Diagnostics 0.18.2 (RimWorld 1.7)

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

Version 0.18.2 adds `CleaningRecovery-*.tsv` for cleansweeper 2856618 and
sky eel 2481350. It records Dubs Bad Hygiene cleaning checks and their existing
results, work selection, job target queues, recovery and message-ID allocation.
Post-load and host join-point checkpoints capture the home-area filth list in
order (up to 512 entries) and ID counters. The 32,768-row journal records
capture, retention, eviction and error counts. These fixed IDs are specific to
the campaign; a different pawn or eel needs a new capture. No work check is
rerun, and the journal does not identify individual short-circuit checks.
Install the same build on both peers and restart. After a desync collect the
newest ZIP and both peers’ matching `CleaningRecovery-*.tsv` and
`Events-*.tsv` files. Build validation completed; live multiplayer validation
is pending.

Version 0.18.1 retains the local acid projectile and spike combat journal, and
the construction and reading journals for the specific pawns and objects in
reports #27, #28 and #30. These are bounded, local-only observations and need
live multiplayer validation; the fixed IDs limit their usefulness for other
cases. They are written at host join points and on desync. The broad thing-ID
allocation trace and its stack-capture overhead are omitted after the statue ID
fix. The earlier targeted quest, hauling and wander hooks are also omitted.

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
