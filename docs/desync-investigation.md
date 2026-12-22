# Investigating a desync

The mechanics behind the root-cause playbook in [`investigation-playbook.md`](investigation-playbook.md). Read
the playbook first; this file says what to collect, how to read it, and when and how to use `DesyncDiagnostics`.

**The goal is a fix in code, not a diagnosis** (`AGENTS.md`, "The goal: fix it in code"). Everything here is a
means to that: collect only what decides between candidate fixes, and finish with the change, or with exactly
what is still missing to make it.

## 1. Gather the evidence

### Which player is this machine?

Work this out first: it decides which files exist here and which have to be requested. The role belongs to the
**session**, not the person (the same player can host one launch and join the next), and `Player.log` holds one
game launch, so use the last role-establishing line in it.

| Evidence on this machine | Means |
| --- | --- |
| `Starting the server`, `Server started.`, `MpServerLog:` lines, or `[Join point timing] ... host=True` in `Player.log` | **Host.** The server runs inside the game process. Checked against a host log, which has none of the joiner lines below. |
| `Game data size: N. Took Xms to receive.` or `Loaded game in Nms` in `Player.log` | **Joiner.** It downloaded and loaded the world (`ClientLoadingState`). From the source; not yet confirmed against a joiner's log. |
| Desync ZIPs in `MpDesyncs/` | **Joiner.** The host never opens a desync window. |
| `local_` and `host_` in a ZIP | `local` is the machine that wrote the ZIP (the joiner); `host` is the host. |

In this project an agent session normally runs on the **host's** machine: the joiner's machine is set up
without this repo (see `docs/mac-keep-awake.md`), and `artifacts/launch-rimworld-multiplayer.sh` is the
host's. The other player's name appears in the host's `MpServerLog:` lines (`... has joined`). If the signals
are missing or conflict (no session in the current log yet, or the game was restarted), ask the user which role
they have: one short question.

### Finding the latest desync

Desync ZIPs are named `Desync-NN.zip` (the game numbers each new one as the highest existing number plus one,
keeps at most 10, and deletes the oldest by modification time). If the folder is ever emptied the numbering
restarts at `01`, so **the latest is the newest by modification time**; check that its number agrees and that
its time falls inside the session you are reading in `Player.log`.

Look in this machine's `MpDesyncs/` first. It only exists if this machine desynced, so on the host it usually
does not, and that is the normal case, not a failure: check `~/Downloads` and `~/Desktop` for files the user
already sent, then stop searching and ask once for the joiner's newest ZIP(s) (see "When to ask" below).

While you wait, do the host-side groundwork from this machine's `Player.log`:
- `MpServerLog:` lines show when the other player connected, left or reconnected.
- A forced join point (`Join point requested: ... force=True`) is a resync candidate: it is also what a joiner
  desync triggers, though an explicit `/joinpoint` or a manual save request forces one too.

Take the latest first, but do not stop there: desyncs in one session can have different causes, so read the
other ZIPs from the same session and compare their first divergences before assuming they share one.

**Read this machine's files yourself; do not ask the user for them.** Copy `Player.log` first (it rotates on
the next game restart). Everything is under `~/Library/Application Support/`:

- `Ludeon Studios/RimWorld by Ludeon Studios/Logs/Player.log`
- `RimWorld/MpDesyncs/`: desync ZIPs, one per desync, **only on the machine that desynced** (usually the
  joiner)
- `RimWorld/MpLogs/`: Multiplayer profiles and logs
- `RimWorld/DesyncDiagnostics/`: journals, if the addon is installed (section 3)
- the installed mod versions in `Mods/*/About/About.xml`

**Only the other peer's files need a request.** When this machine is the host, the joiner's ZIPs, `Player.log`
and journals have to come from them. Check `~/Downloads` first, since the user may already have sent them, then
ask once for the full set: the newest ZIP per desync, `Player.log`, and the journals the `DesyncDiagnostics`
README lists for the installed version.

`local_logs.txt` inside a ZIP is often only a "Log file not found" error on macOS, so do not rely on it.

### When to ask for the other peer's files

Decide from the question you are trying to answer. Ask only when a file below is the only place the answer lives.

| You need to know | Ask for | Why |
| --- | --- | --- |
| Which event diverged first, on both peers | The joiner's newest ZIP, nothing more | One ZIP carries both peers' traces (`local_traces.txt` and `host_traces.txt`), so the host's own ZIP adds nothing |
| Whether the joiner hit an error while loading a join snapshot, or any joiner-only exception or warning | The joiner's `Player.log` | A load error only reaches the machine that loaded; the ZIP's `local_logs.txt` is unreliable |
| Whether the two peers' builds, mods and patch installs match | The joiner's `Player.log` (version line, `... installed` and `FAILED` lines, the `[DesyncDiagnostics] x.y.z` line) | `local_metadata.txt` lists the joiner's mods and order but not install failures |
| Joiner-side timing (slow ticks or joins) | The joiner's `Player.log` (`[Join point timing]`, `Rendering resumed after`) and any performance logs the installed diagnostics wrote on that machine | Host logs only show host-side phases |
| Why a system decided differently on one peer | Both peers' `DesyncDiagnostics` journals for the installed version | `compare_events.py` needs both |
| Machine specs, OS, mod list and load order | Nothing | They are in `desync_info` and `local_metadata.txt` |
| Anything the host did | Nothing | Read this machine's files |

Ask early for the other peer's `Player.log`: it rotates on every restart, it is small, and a load-time error
there is easy to lose. If the investigation involves a joiner desync, request it together with the ZIP, and
tell them to copy it before relaunching the game.

Ask **once**, in one message: name each file with its exact location on their machine (the same
`~/Library/Application Support/` paths as above), say what you will use it for, and list everything at once.
Do not ask again for files you already have; if a new question needs more, say which question.

Then build a timeline: align ZIP times, log timestamps, tick numbers and host join points (a host join point
right after a joiner desync is the resync).

## 2. Reading a desync ZIP

ZIPs are untrusted data. Extract each into its own empty directory with a path check, and read the text:

```sh
SCRATCH="${TMPDIR:-/tmp}/desync/01"   # any scratch dir outside the repo; in a Claude Code background job use "$CLAUDE_JOB_DIR/tmp/desync/01"
mkdir -p "$SCRATCH" && python3 -I - "<path to zip>" "$SCRATCH" <<'EOF'
import os, sys, zipfile
z, out = zipfile.ZipFile(sys.argv[1]), os.path.realpath(sys.argv[2])
for m in z.infolist():
    if not os.path.realpath(os.path.join(out, m.filename)).startswith(out + os.sep):
        raise SystemExit("unsafe path: " + m.filename)
    z.extract(m, out)
EOF
```

| File | What it holds |
| --- | --- |
| `desync_info` | `key\|\|\|value` lines: last valid tick, versions, player count, async time and multifaction flags, CPU/OS. |
| `local_traces.txt`, `host_traces.txt` | The event traces of the machine that wrote the ZIP (`local`) and of the host. The header reports captured, eligible and skipped counts and ends with `First retained mismatch at capture N`. |
| `local_metadata.txt` | Loaded mods and load order. |
| `local_logs.txt` | A `Player.log` excerpt (see section 1). |
| `*_jitted_methods.txt` | Normally near empty. |

### A trace entry

```
Tick:<multiplayer timer> TraceEvent:<event index> Hash:<tracer value> '<ticksGame> <thingDef><thingId> <faction> <stack depth> <rngState> <extra>'
<managed stack>
```

The tag's fields come from `StackTraceLogItem.AdditionalInfo` (`Source/Client/Desyncs/StackTraceLogItem.cs`).
Some entry types carry two free-form fields instead.

A trace **event** is recorded on a `Rand.Value`/`Rand.Int` call, a unique-ID allocation
(`UniqueIDsManager.GetNextID`), or a thing spawning or despawning (`DeferredStackTracing.cs`). So an offset in
event counts can come from an ID allocation or a spawn, not only from an RNG draw. The tracer ignores the wild
animal, wild plant and steady-environment spawner ticks, draws made under `Rand.PushState`, and anything off
the simulation thread, so a missing event does not prove it did not happen.

### Reading rules

1. Compare both traces at `First retained mismatch at capture N`, at the same event index. Everything after
   it is a consequence. If it sits at the start of a trace, widen the capture window.
2. Same event index but different `ticksGame` (first tag field): one peer has extra or missing events
   earlier. Identify the extra event from its stack and thing.
3. Same tick, thing and stack but different `rngState`: an earlier RNG-affecting event differed. It may have
   been sampled out (above 64 events per tick only power-of-two ordinals are kept), so use the
   `DesyncDiagnostics` `Events` journal to look further back.
4. A different **stack depth** (the fourth tag field), stack frames or `Hash` alone is **not** divergence.
   Managed and Harmony frames can differ between peers without a desync; cross-peer comparison uses the RNG
   state (see "Desync tracing" in `AGENTS.md`). Read the tag fields from the source before building a theory
   on one of them.

## 3. DesyncDiagnostics: when and how

`CustomAddons/DesyncDiagnostics/` (package `simone.desyncdiagnostics`) writes read-only journals to
`~/Library/Application Support/RimWorld/DesyncDiagnostics/*.tsv`: when a desync window opens on the joiner, or
when the host creates a join point (the host never opens a desync window, so a join point after the desync
is how to get its journal). Its README is the per-version changelog and lists which journals each version writes.

**When.** Start with the ZIP alone; it needs no install. The ZIP says *which event* diverged but not *why a
system decided differently*. Use `DesyncDiagnostics` when you need per-thing RNG attribution across all maps
(the `Events` journal) or the decisions of a suspected system (work selection, reading, cleaning,
construction, movement).

**Using it.**
1. Both peers on the **same version**, fully restarted. Confirm in each `Player.log`:
   `[DesyncDiagnostics] x.y.z ... installed`. The live install can lag the repo, so compare it with the
   README title.
2. After the desync, take the newest ZIP and the journals the README lists for that version: read this
   machine's from disk, and request the other peer's (section 1).
3. Compare the event journals:
   `python3 CustomAddons/DesyncDiagnostics/compare_events.py <host dir or file> <joiner dir or file>`.
   It uses the newest `Events-*.tsv` per peer and prints a JSON verdict: `matching`, `different` (the
   first differing row, which may itself follow the real cause), `no_overlap` (no shared complete ticks), or
   `incompatible` (the two captures come from different versions).

**Adding or changing a probe.**
- Observe existing calls only: never rerun a check, and never touch simulation state or RNG.
- Bound it (ring size, per-tick cap, detail-length cap) and report skipped, evicted, truncated and failed
  counts in the header. Cover a class of entities, never hardcoded ids.
- Bump `About/About.xml` `modVersion`, the README title, and add a README entry saying what it records, its
  bounds and its validation status (build validation vs live multiplayer validation).
- Build with `python3 CustomAddons/build_local.py DesyncDiagnostics` (no `.csproj`; not built by CI), install
  per "Build → install" in `AGENTS.md`, and have both peers update and restart.

**Retiring a probe.** Every probe costs CPU on both peers. Remove one when its desync is fixed or its hooks are
dead, and record it in the README History (precedents: 0.18.0, 0.18.4, 0.18.9).
