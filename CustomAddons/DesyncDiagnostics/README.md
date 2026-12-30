# Desync Diagnostics 0.18.30 (RimWorld 1.7)

Read-only diagnostics for the current class of hauling and unfinished-work desyncs.
The package ID and assembly are `simone.desyncdiagnostics` and
`DesyncDiagnostics.dll`. Install the same build on both peers and fully restart.
For investigation guidance, see [`docs/desync-investigation.md`](../../docs/desync-investigation.md).

The addon writes bounded, local-only journals when a desync occurs on the joiner
and at host join points. It observes existing calls and does not replay checks.
Headers report captured, retained, evicted, skipped and failed records as applicable.

- `Recreation-*.tsv` temporarily records existing recreation eligibility, chance,
  job choices and RNG states. It retains 32,768 rows, with 512 per tick; hook
  failures, skips and errors are reported. Some mod hooks and inlined calls may
  escape capture.
- `WorldPawns-*.tsv` temporarily records world-pawn lifecycle, actual mothball
  decisions and garbage-collector keep reasons. It retains 65,536 rows and
  limits capture to 8,192 rows per tick; skips and errors are reported.
- `Events-*.tsv` records RNG changes during `Thing.DoTick` on all maps and
  join-point/reload boundaries. It retains 262,144 records.
- `HaulSelection-*.tsv` records haul candidates, actual forbidden, reservation,
  carry and auto-haul results, raw unfinished-item and bill binding fields, storage
  checks and haul job starts. It retains 4,096 rows, with at most 128 selections
  or starts per tick and 32,768 detail characters per selection. Quiet storage
  group checks are counted; omitted entries and skipped calls are reported.
- `CraftingProgress-*.tsv` records existing crafting progress before and after
  recipe work ticks, actual stat results, the tick delta and RNG state. It retains
  16,384 rows, limits capture to 128 rows per tick and 4,096 detail characters,
  and reports skips, evictions, omissions and errors.
- `WorkSelection-*.tsv` records actual work priorities, giver and candidate
  results, and selected jobs for all pawns, including interruptions to bills.
  It retains 8,192 rows, with at most 512 rows per tick and 16,384 detail
  characters per selection.
- `JobIds-*.tsv` records actual shared job-ID allocations and observed job-maker
  results with tick, context and current thing. Interface or synchronized-command
  allocations additionally record a bounded stack. It retains 131,072 rows,
  limits capture to 512 rows per tick and stacks to 2,048 characters, and reports
  skips, evictions, truncations, errors and hook counts. Inlining or unhooked mod
  paths may leave gaps; negative interface-only IDs are not recorded.

Inlined calls, mod overrides and other Harmony patches can bypass hooks; bounded
journals can omit or evict data. These diagnostics cost CPU, memory and dump I/O.
After a desync, collect the newest ZIP and both peers' seven journals.

Build from the repository root with `python3 CustomAddons/build_local.py DesyncDiagnostics`.
The script uses the installed RimWorld 1.7 assemblies and the local dotnet SDK
(or `RWM_DOTNET`).

## History

- 0.18.30 removes the global job-transition hooks, research-analysis hooks and bill-movement tick hook to reduce overhead. Other hauling, crafting, job-ID, recreation and world-pawn journals remain. The 1.7 build passed and the removed hooks were checked in the compiled assembly; live overhead measurement is pending.

- 0.18.29 extends the temporary research journal with actual cost factors, faction, tech level and Tech Advancing base level. The 1.7 build and isolated cost-factor hook check passed; full hook and live validation are pending.

- 0.18.28 adds targeted bill-movement diagnostics; the 1.7 build and isolated hook installation passed. Live validation and overhead measurement are pending.

- 0.18.27 temporarily adds recreation-selection diagnostics; 1.7 build and standalone core hook installation passed; some mod hooks require in-game validation and overhead has not been measured.

- 0.18.26 temporarily adds world-pawn lifecycle diagnostics; 1.7 build and isolated hook installation passed; live validation and overhead measurement pending.

- 0.18.25 temporarily restores research analysis and records actual job-end
  condition results; 1.7 build passed. Live hook and overhead validation pending;
  standalone hook validation requires the Unity runtime.

- 0.18.24 adds a bounded job-ID journal. The 1.7 build and isolated hook-install
  checks passed; live validation and overhead measurement are pending.

- 0.18.23 adds the crafting progress journal. The 1.7 build and isolated hook-install
  checks passed; live validation and overhead measurement are pending.

- 0.18.22 retires the unrelated targeted journals, medical-bed action capture,
  gas snapshots and manager-stage hooks. The baseline RNG trace and the three
  hauling/work/job journals remain. The 1.7 build and isolated hook-install checks
  passed; live multiplayer validation and overhead measurement are pending.
- 0.18.21 expanded the haul journal with actual eligibility results and raw
  unfinished-item bindings.
- 0.18.14–0.18.20 introduced the retained job-transition, haul and work
  instrumentation, alongside temporary probes retired in 0.18.22.
