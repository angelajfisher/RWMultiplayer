# Desync Diagnostics 0.18.22 (RimWorld 1.7)

Read-only diagnostics for the current class of hauling and unfinished-work desyncs.
The package ID and assembly are `simone.desyncdiagnostics` and
`DesyncDiagnostics.dll`. Install the same build on both peers and fully restart.
For investigation guidance, see [`docs/desync-investigation.md`](../../docs/desync-investigation.md).

The addon writes bounded, local-only journals when a desync occurs on the joiner
and at host join points. It observes existing calls and does not replay checks.
Headers report captured, retained, evicted, skipped and failed records as applicable.

- `Events-*.tsv` records RNG changes during `Thing.DoTick` on all maps and
  join-point/reload boundaries. It retains 262,144 records.
- `HaulSelection-*.tsv` records haul candidates, actual forbidden, reservation,
  carry and auto-haul results, raw unfinished-item and bill binding fields, storage
  checks and haul job starts. It retains 4,096 rows, with at most 128 selections
  or starts per tick and 32,768 detail characters per selection. Quiet storage
  group checks are counted; omitted entries and skipped calls are reported.
- `WorkSelection-*.tsv` records actual work priorities, giver and candidate
  results, and selected jobs for all pawns, including interruptions to bills.
  It retains 8,192 rows, with at most 512 rows per tick and 16,384 detail
  characters per selection.
- `JobTransitions-*.tsv` records pawn job starts and endings, targets, conditions
  and bounded managed stacks. It retains 8,192 rows, with at most 128 per tick
  and 4,096 stack characters. Stacks are diagnostic only.

Inlined calls, mod overrides and other Harmony patches can bypass hooks; bounded
journals can omit or evict data. These diagnostics cost CPU, memory and dump I/O.
After a desync, collect the newest ZIP and both peers' four journals.

Build from the repository root with `python3 CustomAddons/build_local.py DesyncDiagnostics`.
The script uses the installed RimWorld 1.7 assemblies and the local dotnet SDK
(or `RWM_DOTNET`).

## History

- 0.18.22 retires the unrelated targeted journals, medical-bed action capture,
  gas snapshots and manager-stage hooks. The baseline RNG trace and the three
  hauling/work/job journals remain. The 1.7 build and isolated hook-install checks
  passed; live multiplayer validation and overhead measurement are pending.
- 0.18.21 expanded the haul journal with actual eligibility results and raw
  unfinished-item bindings.
- 0.18.14–0.18.20 introduced the retained job-transition, haul and work
  instrumentation, alongside temporary probes retired in 0.18.22.
