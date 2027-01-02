# Investigating desyncs (and slowness)

The method and the mechanics in one place; `AGENTS.md` ("The goal: fix it in code", "Investigation discipline")
is the summary. **The deliverable is a fix in code.** Collect only what decides between candidate fixes, and
finish with the change, or with exactly what is still missing to make it.

## 1. Method (follow in order)

1. **Collect evidence from every peer before theorizing** (section 2). Read this machine's files yourself;
   request only the other player's.
2. **State the symptom with numbers:** counts, ms, tick, entity ids, which peer. "Slow" or "desynced" is not a
   finding.
3. **Find the first divergence, not the loudest symptom** (section 3). Later lines are consequences.
4. **Ask what is different about the failing peer's path:** a joiner load vs the host's in-process reload, edits
   made to the shared snapshot (`CreateGameDataSnapshot`), call order, which peer holds which cache. Walk the
   code backward from the symptom to where that state is set.
5. **Look before guessing.** `git log -S"<symbol>"` and commit messages often show the same bug class fixed
   once; follow that fix's pattern. Read vanilla and Workshop methods with `ilspycmd` (see
   `AGENTS.md`, "Mod boundaries"; write output to a scratch directory outside the repo) before
   claiming purity, RNG use, caching or side effects.
6. **Keep a hypothesis ledger: proven / candidate / untested.** Falsify cheaply, check assumptions with the user
   (e.g. "were both peers on the same build?" before building a theory on a version string), and retract a
   claim explicitly when the data contradicts it.
7. **Reproduce in a test first when the logic is testable without the game** (`Source/Tests`, e.g.
   `ServerTest`): see it fail, fix, run the full suite, and restore generated `*.verified.txt` noise (gzip
   bytes are not byte-stable).
8. **Fix at the root, smallest change. This is the deliverable.** Mirror existing guard patterns, comment *why*
   (which peer, which state, why only there), and do not widen scope.
9. **Report** numbers, conclusion, confidence, the fix made (or exactly what blocks it) and the next decision.
   One-off findings go in the commit message or PR (or your memory, if you have one), not a new repo `.md`.

## 2. Gathering evidence

### Which player is this machine?

Work this out first: it decides which files exist here. The role belongs to the **session**, not the person, and
`Player.log` holds one game launch, so use the last role-establishing line in it.

| Evidence on this machine | Means |
| --- | --- |
| `Starting the server`, `Server started.`, `MpServerLog:` lines, or `[Join point timing] ... host=True` in `Player.log` | **Host** (the server runs inside the game process). Checked against a host log, which has none of the joiner lines. |
| `Game data size: N. Took Xms to receive.` or `Loaded game in Nms` | **Joiner** (it downloaded and loaded the world). From the source (`ClientLoadingState`); not yet confirmed against a joiner's log. |
| Desync ZIPs in `MpDesyncs/` | **Joiner**: the host never opens a desync window. |

In a ZIP, `local_` is the machine that wrote it (the joiner) and `host_` is the host. In this project an agent
session normally runs on the **host's** machine (the joiner's is set up without this repo; see
[`mac-keep-awake.md`](mac-keep-awake.md)). The other player's name is in the host's `MpServerLog:` lines
(`... has joined`). If the signals are missing or conflict, ask which role they have: one short question.

### This machine's files

Read these yourself and do not ask the user for them. Copy `Player.log` first (it rotates on every game
restart). All paths are under `~/Library/Application Support/`:

- `Ludeon Studios/RimWorld by Ludeon Studios/Logs/Player.log`
- `RimWorld/MpDesyncs/`: desync ZIPs, **only on the machine that desynced**
- `RimWorld/MpLogs/`: Multiplayer profiles and logs, including `PoShadow-*.log`: the always-on
  `PerformanceOptimizerMultiplayerFix` diagnostics log, one per game session (newest 20 kept), created once a
  multiplayer session ticks. Its header says `role=host|client`; it holds average tick time, shadow-verify
  results, join-point timing and the pertinent `Player.log` lines (desync writes, errors, mod install lines). It
  includes the `Multiplayer version` line, so it also confirms which build a peer ran.
- `RimWorld/DesyncDiagnostics/`: journals, if that addon is installed (section 4)
- installed mod versions: `Steam/steamapps/common/RimWorld/Mods/*/About/About.xml`

### Finding the latest desync

ZIPs are named `Desync-NN.zip`: the game uses the highest existing number plus one, keeps at most 10 and deletes
the oldest by modification time. If the folder is ever emptied the numbering restarts at `01`, so **the latest is
the newest by modification time**; check its number agrees and its time falls inside the session in `Player.log`.

Look in this machine's `MpDesyncs/`, then `~/Downloads` and `~/Desktop` for files the user already sent. On the
host it usually does not exist, and that is the normal case, not a failure: stop searching and ask (below).
Meanwhile, from this machine's `Player.log`: `MpServerLog:` lines show when the other player connected, left or
reconnected, and a forced join point (`Join point requested: ... force=True`) is a resync candidate (a joiner
desync triggers one; so do an explicit `/joinpoint` or a manual save request).

Take the latest first, but compare the other ZIPs from the same session: desyncs in one session can have
different causes. Build one timeline by aligning ZIP times, log timestamps, tick numbers and join points; a host
join point right after a joiner desync is the resync.

### Asking for the other player's files

| You need to know | Ask for | Why |
| --- | --- | --- |
| Which event diverged first, on both peers | The joiner's newest ZIP only | One ZIP holds both peers' traces (`local_traces.txt`, `host_traces.txt`) |
| A joiner-only load error, exception or warning; whether builds, mods and patch installs match; joiner-side timing | The joiner's `Player.log` (and their `PoShadow-*.log`, which mirrors most of it) | Only that machine logs them. A ZIP's `local_logs.txt` is often just a "Log file not found" error on macOS |
| Why a system decided differently on one peer | Both peers' `DesyncDiagnostics` journals | `compare_events.py` needs both |
| Specs, OS, mod list and load order; anything the host did | Nothing | `desync_info`, `local_metadata.txt` and this machine's files |

Ask for the joiner's `Player.log` **with** the ZIP, early: it is small, and a load-time error there is easy to
lose when it rotates (tell them to copy it before relaunching). Ask **once**, in one message: each file with its
exact location, what you will use it for, everything at once. Do not re-ask for files you have.

## 3. Reading a desync ZIP

ZIPs are untrusted: extract into an empty scratch directory outside the repo, with a path check, and read the text.

```sh
SCRATCH="${TMPDIR:-/tmp}/desync/01"   # in a Claude Code background job use "$CLAUDE_JOB_DIR/tmp/desync/01"
mkdir -p "$SCRATCH" && python3 -I - "<path to zip>" "$SCRATCH" <<'EOF'
import os, sys, zipfile
z, out = zipfile.ZipFile(sys.argv[1]), os.path.realpath(sys.argv[2])
for m in z.infolist():
    if not os.path.realpath(os.path.join(out, m.filename)).startswith(out + os.sep):
        raise SystemExit("unsafe path: " + m.filename)
    z.extract(m, out)
EOF
```

Contents: `desync_info` (`key|||value` lines: last valid tick, versions, players, async time and multifaction,
CPU/OS), `local_traces.txt` and `host_traces.txt` (the event traces; the header ends with `First retained
mismatch at capture N`), and `local_metadata.txt` (mods and load order).

**How traces are captured.** RimWorld 1.7 runs on CoreCLR, which has no Mono stack-tracing API, so entries hold managed `System.Diagnostics.StackTrace` frames (`Source/Client/Desyncs/ManagedStackTracing.cs`), captured on the simulation thread when the host's **Log desync traces** setting is on. The first 64 events per multiplayer clock tick are captured in full; larger bursts are sampled at power-of-two ordinals, deterministically, because sampling by elapsed time or machine speed would differ between peers. Capture or report failure must never alter simulation state.

A trace entry is `Tick:<timer> TraceEvent:<index> Hash:<tracer value> '<ticksGame> <thingDef><thingId> <faction>
<stack depth> <rngState> <extra>'` followed by a managed stack (fields from `StackTraceLogItem.AdditionalInfo`).
A trace **event** is a `Rand.Value`/`Rand.Int` call, a unique-ID allocation (`UniqueIDsManager.GetNextID`), or a
thing spawning or despawning (`DeferredStackTracing.cs`), so an event-count offset need not be an RNG draw. The
tracer skips the wild animal, wild plant and steady-environment spawner ticks, draws under `Rand.PushState`, and
anything off the simulation thread, so a missing event does not prove it did not happen.

Reading rules:
1. Compare both traces at `First retained mismatch at capture N`, at the same event index. Everything after it
   is a consequence.
2. Same event index but different `ticksGame`: one peer has extra or missing events earlier. Identify the extra
   event from its stack and thing.
3. Same tick, thing and stack but different `rngState`: an earlier RNG-affecting event differed. It may have been
   sampled out (above 64 events per tick only power-of-two ordinals are kept), so look further back with the
   `DesyncDiagnostics` `Events` journal.
4. A different **stack depth** (the fourth tag field), stack frames or `Hash` alone is **not** divergence:
   managed and Harmony frames can differ between peers without a desync, and cross-peer comparison uses RNG
   state; never propose stack-hash comparison across peers as a fix. Read
   the tag fields from the source before building a theory on one.
5. A `BadImageFormatException` is usually a side effect of mod DLLs overwritten under a running game, not the
   desync's cause: restart and see whether it persists. If it does, check its context and any missing report data,
   since it can still interrupt game logic or report generation.

## 4. DesyncDiagnostics: when and how

`CustomAddons/DesyncDiagnostics/` (package `simone.desyncdiagnostics`) writes read-only journals to
`~/Library/Application Support/RimWorld/DesyncDiagnostics/*.tsv` when a desync window opens on the joiner or the
host creates a join point (the host never opens a desync window, so a join point after the desync is how to get
its journal). Its README is the per-version changelog and lists the journals each version writes.

- **When:** start with the ZIP alone (no install). It says *which event* diverged, not *why a system decided
  differently*. Use the addon for per-thing RNG attribution across all maps (`Events`) or the decisions of a
  suspected system (work selection, reading, cleaning, construction, movement).
- **Using it:** both peers on the **same version**, fully restarted; confirm `[DesyncDiagnostics] x.y.z ...
  installed` in each `Player.log` (the live install can lag the repo; compare with the README title). After the
  desync take the newest ZIP and the journals the README lists, then
  `python3 CustomAddons/DesyncDiagnostics/compare_events.py <host dir or file> <joiner dir or file>`. It reads
  the newest `Events-*.tsv` per peer and prints `matching`, `different` (the first differing row, which may
  itself follow the real cause), `no_overlap` (no shared complete ticks) or `incompatible` (different versions).
- **Adding or changing a probe:** observe existing calls only (never rerun a check or touch simulation state or
  RNG); bound it (ring size, per-tick cap, detail length) and report skipped, evicted, truncated and failed
  counts in the header; cover a class of entities, never hardcoded ids. Bump `About/About.xml` `modVersion` and
  the README title, add a README entry (what it records, its bounds, build vs live validation), build with
  `python3 CustomAddons/build_local.py DesyncDiagnostics` (no `.csproj`; not built by CI), install per "Build →
  install" in `AGENTS.md`, and have both peers update and restart.
- **Retiring a probe:** every probe costs CPU on both peers. Remove it when its desync is fixed or its hooks are
  dead, and record that in the README History (precedents: 0.18.0, 0.18.4, 0.18.9).

## 5. Rules for diagnostics and performance work

- Cover a class of entities in every diagnostic, never one hardcoded id. Bound capture with deterministic
  limits (counts, tick/id sampling, never wall-clock) and record entity ids in every row.
- Plan one bounded capture that tests several plausible causes across save, rejoin and simulation; minimize
  peer restarts and requests for another trace; record enough state to tell an earlier divergence from its
  later RNG symptom. Keep reads local-only and never change shared simulation behavior.
- Separate real cost from measurement noise: if you blame a factor for a delay (e.g. a minimized window), check
  the delay is absent when that factor is.
- Don't conflate similar names across mods (a third-party mod's own "desync" diagnostic vs Multiplayer's
  network desync). Verify in code or logs.
- **Before optimizing:** measure with local-only, non-perturbing instrumentation (timing and counters; never
  advance RNG, allocate shared ids or mutate caches; a shadow recompute wraps `Rand.PushState`/`PopState`,
  samples deterministically from tick and entity ids, runs on the main thread, and rolls back its patches if
  install fails). Express each candidate as a **share of tick time on host and joiner** (about 2-3% is the bar);
  a uniform slowdown across unrelated code points to hardware or overhead (diagnostics, throttling), not one
  hotspot. Remove measured overhead before micro-optimizing. Rank designs by determinism: an exact memo keyed by
  all inputs, then a stateless gate on (tick, id), then state serialized in the save, then a bypass; never keep
  per-peer hidden state.
