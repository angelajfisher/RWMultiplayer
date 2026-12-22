# AGENTS.md

Guidance for working in this repository. This is a [heavily customized fork](https://github.com/angelajfisher/RWMultiplayer) of
[rwmt/Multiplayer](https://github.com/rwmt/Multiplayer), updated for 1.7.
The aim is a playable, responsive, **deterministic** multiplayer game with
actionable desync reports and minimal behavior changes. Performance work must
never trade away shared-simulation determinism.

`CLAUDE.md` is a symlink to this
file.

## The goal: fix it in code

When you investigate a desync, slowness, or any "find the cause" task, **the deliverable is a fix in code, not
a diagnosis.** Logs, reports and diagnostics are how you get there. Work with the fix in mind from the first
step:

1. **Start from the end.** Decide early what kind of change would resolve it (the core fork, an addon per
   [`docs/mod-boundaries.md`](docs/mod-boundaries.md), or a Harmony patch) and collect only the evidence that decides between
   candidate fixes.
2. **Finish with the fix.** Implement it, test it as far as you can without a live game (a test that fails
   before and passes after in `Source/Tests`, a clean 1.7 build), and take it through "Making changes". Do not
   stop at "here is what I found".
3. **If you cannot fix it yet, say exactly why:** the evidence still missing, the smallest instrumentation that
   would produce it (see `docs/desync-investigation.md`), and the one question that unblocks you. That is a
   stage of the work, not a finished report.
4. **A stopgap is not the fix.** Disabling a feature, clearing a cache, turning off tracing, changing a
   setting, or making one peer tolerate a divergence can show where the problem is, but they hide the symptom
   instead of removing the cause. Label them as experiments and keep going to the cause.
5. **Do not ship a guess as the fix.** Name the mechanism your change removes, state your confidence, and say
   how a live session will confirm it. Never trade determinism for speed or for a smaller diff.

## Start here by task

- **A desync ("check the latest desync", "find the cause and fix")**: [`docs/desync-investigation.md`](docs/desync-investigation.md)
  (what to collect, how to read a desync ZIP, when and how to use `DesyncDiagnostics`), then
  [`docs/investigation-playbook.md`](docs/investigation-playbook.md) and "Desync tracing (CoreCLR / 1.7)".
- **Slow joins, TPS, or an optimization idea**: "Join-point pipeline", "Performance Optimizer caches and
  determinism", then "Before optimizing anything" in [`docs/investigation-playbook.md`](docs/investigation-playbook.md).
- **A mod conflict, or where a fix belongs**: [`docs/mod-boundaries.md`](docs/mod-boundaries.md).
- **Building, installing or committing**: "Making changes" and "Build and validate".
- **Mac sleeping, or a black screen after a Steam update**: "Keeping the Mac awake".

## Safety

- Preserve existing uncommitted work. Do not `git reset`/`clean`/`checkout --`
  over local changes without checking `git status` first and confirming
  nothing important would be discarded. Ask before any destructive or
  irreversible action.
- Never overwrite or edit a campaign save without explicit direction and a
  backup. Isolated copies of saves/test data for read-only diagnosis are fine.
- When performance is uncertain, instrument and test a narrow hypothesis
  rather than disabling behavior or hiding errors. Keep proven causes,
  candidate causes, and untested changes clearly distinct when reporting
  findings.

## Investigation discipline

Follow the playbook in order, always serving "The goal: fix it in code". The full text, with the reasons and the
standing rules for diagnostics, is [`docs/investigation-playbook.md`](docs/investigation-playbook.md); desync
mechanics are in [`docs/desync-investigation.md`](docs/desync-investigation.md).

1. Collect evidence from every peer first: read this machine's files yourself, request only the other player's.
2. State the symptom with numbers.
3. Find the first divergence, not the loudest symptom. A different stack depth or `Hash` alone is not divergence.
4. Ask what is different about the failing peer's path, and walk the code backward from the symptom.
5. Check history (`git log -S`) before inventing, and decompile instead of guessing.
6. Keep a hypothesis ledger (proven / candidate / untested) and retract what the data contradicts.
7. Reproduce in a test first when the logic is testable without the game.
8. Fix at the root, smallest change. This is the deliverable.
9. Report numbers, conclusion, confidence, the fix made (or exactly what blocks it) and the next decision.

Standing rules for diagnostics: cover a class of entities, never one hardcoded id; bound capture with
deterministic limits; keep reads local-only and never change shared simulation behavior; separate real cost from
measurement noise; don't conflate similar names across mods; managed CoreCLR stack traces are diagnostic-only,
and cross-peer comparison uses RNG state.

## Making changes

When making changes in this repo, ensure you follow these steps:

1. Before reading or writing code, `git fetch` and base your work on `origin/dev`. The local `dev` branch
   can lag it, so check `git log -1 origin/dev` rather than assuming `dev` is current.
2. Prompt the user and ask them whether you need to open a PR for the changes you plan to make.
3. If planning to open a PR, create a branch off `origin/dev`. Else, work on `dev`. In an isolated worktree
   `dev` is usually checked out by the main checkout, so commit on the worktree's branch and push it to
   `dev` (`git push origin HEAD:dev`) only when the user has told you to.
4. For making the changes themselves, see the "Build and validate" section below.
5. Once changes are made and the user signs off, immediately commit and push. Then, if applicable, open a PR.
   If the user says to hold, commit locally only and say so.

### Build and validate

Local SDK pinned via `global.json` (10.0.100). A representative build:

```sh
DOTNET_CLI_HOME="$PWD/artifacts/tooling/home" \
NUGET_PACKAGES="$PWD/artifacts/tooling/nuget" \
DOTNET_CLI_TELEMETRY_OPTOUT=1 MSBUILDDISABLENODEREUSE=1 \
artifacts/tooling/dotnet/dotnet build \
  Source/Client/Multiplayer.csproj \
  -c Release -p:RimWorldVersion=1.7 -p:UseSharedCompilation=false -m:1
```

Addon mods live under `CustomAddons/<name>/` and most build the same way against
their own `.csproj`, substituting `-p:RimWorldVersion=1.7` (addons with a
`Directory.Build.props` default to 1.6, so the flag is required).
Two exceptions: `DesyncDiagnostics` and `Desynctegrator` sources use
`python3 CustomAddons/build_local.py <addon>` to compile directly against the
installed RimWorld 1.7 assemblies; their projects do not have `.csproj` files.

**Build → install is one motion.** After any source change:
1. Build with `-c Release` and confirm **0 errors** before claiming a fix works.
2. Edit the `About.xml` to reflect updated dependencies and/or the description, as applicable.
3. Immediately copy the built DLL and its supporting files (`About/About.xml`, readme, etc.) into the live
   `~/Library/Application Support/Steam/steamapps/common/RimWorld/Mods/<ModName>`
   folder — don't wait to be asked, even if the game is running — unless the user has said to hold the
   install. Back up the files you replace with a timestamp suffix and `cmp` the result.

No other steps needed! Do not build separate artifacts to send to the other players unless explicitly requested.

## Repository layout

- `Source/Client/`, `Source/Common/`, `Source/Tests/` — the Multiplayer mod itself.
  `Source/Directory.Build.props` selects the RimWorld version (`RimWorldVersion`
  property); 1.7 uses `net10.0` and the `RW17` define constant.
- `Source/Common/Version.cs` — wire protocol version. Any
  change to packet layout must bump this, and both peers must run matching
  builds whenever it changes.
- `Languages/` is a **git submodule** (`rwmt/Multiplayer-Locale`). Check its
  status separately from the main repo when committing or packaging. This
  fork has no personal fork of that repo to push fork-specific translation
  additions to, so those live in `LanguageOverrides/` in the main repo
  instead, applied over the submodule checkout by `./apply-language-overrides.sh`.
  Run that script after cloning or after any `git submodule update` touching
  `Languages/` — that command resets the submodule to upstream content and
  would otherwise silently drop the additions. If `Multiplayer-Locale` ever
  gets its own personal fork, move these additions there instead and retire
  this script.
- `CustomAddons/` holds every custom addon mod — see the table below.
- `artifacts/` is gitignored: local build tooling, isolated build copies, and packaged distribution zips. Not a source
  of truth — the real source lives in `Source/` and `CustomAddons/`. Two files
  here are load-bearing despite that, not disposable clutter from a packaging
  run: `artifacts/launch-rimworld-multiplayer.sh` (the host's live Steam
  launch-option wrapper — edited in place, never copied, see "Keeping the Mac
  awake" below) and `artifacts/RimWorld-Multiplayer-setup.zip` (the equivalent
  installer bundle for the joiner's machine). Don't delete either as part of
  an `artifacts/` cleanup without checking first.
- `/1.7/AssembliesCustom` and `/1.7/Assemblies` (gitignored, like the 1.6
  `/AssembliesCustom`/`/Assemblies` equivalents at repo root) are **not**
  disposable clutter — every `CustomAddons/<addon>/Directory.Build.props`
  resolves `MpAssembliesPath` against them to find `Multiplayer.dll`/
  `MultiplayerCommon.dll` at build time.
- `native/` documents the historical 1.6 Mono/macOS stack tracer and profiling
  notes; don't assume it describes current 1.7 (CoreCLR) behavior.

## Installed game, logs, and data locations

Host Steam root: `~/Library/Application Support/Steam/steamapps/common/RimWorld/`.

- Live mods install under `RimWorld/Mods/`. Workshop mods live separately under
  `~/Library/Application Support/Steam/steamapps/workshop/content/294100/` — never
  install/copy a subscribed Workshop mod into `Mods/`, and never edit a Workshop
  mod's files (see "Mod boundaries" below).
- Multiplayer's 1.7 assemblies: `RimWorld/Mods/Multiplayer/1.7/AssembliesCustom/`.
  English strings: `RimWorld/Mods/Multiplayer/1.7/Languages/English/Keyed/Multiplayer.xml`.
- Game log: `~/Library/Application Support/Ludeon Studios/RimWorld by Ludeon Studios/Logs/Player.log`.
  It can be overwritten on the next game restart — read it promptly and check
  timestamps rather than assuming it covers the session you think it does.
- Multiplayer user data: `~/Library/Application Support/RimWorld/`. Profiles
  under `MpLogs/`, desync reports
  under `MpDesyncs/` — **only on the machine that actually desynced.** The host
  generally does not have the joiner's desync report; it has to be requested
  from the joiner (check `~/Downloads` for files already sent). Read this
  machine's own copies directly instead of asking. Always use the *newest desync
  ZIP*, not just a log, when diagnosing a desync — it contains local/host
  traces, metadata, and possibly a replay, none of which are visible from logs
  alone.
- Several Steam `.app` copies can coexist (e.g. a current build alongside old
  or special-purpose investigation copies). Resolve which `.app` and Steam
  launch configuration is actually in use before changing any of them.
  `RimWorld Multiplayer.app`, next to the normal `RimWorld.app`, is one of
  these: a separate ad-hoc-resigned copy created specifically for the
  keep-awake fix (see "Keeping the Mac awake" below and
  `docs/mac-keep-awake.md`), not a Workshop or vanilla artifact.

## Keeping the Mac awake during multiplayer sessions

Full explanation and history: [`docs/mac-keep-awake.md`](docs/mac-keep-awake.md). The rules that matter
every session:

- macOS App Nap and sleep are independent of RimWorld's `runInBackground`. RimWorld relaunches itself under
  a new detached PID at startup, so anything tied to the original process's lifetime or ancestry
  (`exec caffeinate`) is released too early. The wrapper re-resolves the current PID with `pgrep -f` and
  attaches `caffeinate -w <pid>`.
- Host: `artifacts/launch-rimworld-multiplayer.sh` is wired into Steam's Launch Options; edit it in place.
  Joiner: `artifacts/RimWorld-Multiplayer-setup.zip`. Keep the two in sync (the zip embeds its own copy of
  the wrapper).
- Never patch a signed `RimWorld.app` in place. Use the separate ad-hoc re-signed copy
  `RimWorld Multiplayer.app`, and detect the CPU with `uname -m` instead of hardcoding `arch -arm64`.
- **After every Steam RimWorld update**, quit the game and run `./refresh-multiplayer-app.sh` on both
  machines (the copy is a one-time clone that Steam never updates; a stale one black-screens at startup).
  If `Player.log`'s `Version:` line is older than `RimWorld.app/Version.txt`, check this first.
- Saves that stall while the window is hidden are a separate in-game cause that keeping the Mac awake does
  not fix: see `RunUndrawnLongEvents` in `Source/Client/Patches/LongEvents.cs`.

## Multiplayer design and architecture notes

### Join-point pipeline

A join point (a new/rejoining player receiving a consistent world snapshot) runs
through `AsyncWorldTimeComp` (schedules the long event) and
`Source/Client/Saving/SaveLoad.cs`:

1. **Save** the current game state (`SaveGameData`).
2. **Reload** it in-process via `LoadInMainThread` — a full deserialize into
   brand-new `Map`/`World` objects. This is done specifically to get a clean,
   deterministic byte snapshot, not for any rendering reason.
3. **State restoration** (re-attach selection, chat window, faction, etc.).
4. **Snapshot** creation (`CreateGameDataSnapshot`) — the actual bytes that get
   uploaded are finalized here.
5. **Send** (`SendGameData`) — dispatched immediately after snapshot creation.
6. **Map-drawer regen** (`ReloadOptimization.Complete` /
   `map.mapDrawer.RegenerateEverythingNow()`) — purely local rendering cleanup
   for the host's own screen after the save/reload cycle. This intentionally
   runs **after** the send (not before) — it has nothing to do with the bytes
   already handed to the joiner, so it must never be allowed to block the
   upload again. If you touch this pipeline, preserve that ordering.
7. **Local upload** — a hosted client queues the compressed snapshot directly
   onto its in-process server thread (`Source/Common/Networking/LocalWorldUpload.cs`,
   `NetworkingInMemory.cs`), bypassing the old main-thread dispatch/fragment
   path for the common case of host-and-server-in-one-process. Remote/standalone
   paths are unchanged.

When a join point feels slow, break the `[Join point timing]` log lines down by
phase before guessing at a cause — `save`, `reload`, `state restoration`,
`snapshot`, `redraw`, and the upload lines are all logged separately, and the
dominant cost is not always the same one each time. Also check for `Rendering
resumed after N s minimized` lines near the same timestamps — time spent with
the host window minimized/backgrounded shows up as main-thread stalls in this
pipeline and is a confound, not a pipeline cost, when comparing timings.

### Desync tracing (CoreCLR / 1.7)

`BadImageFormatException` can be a misleading desync investigation lead when
local mod DLLs have been overwritten while the game is running: suspect the
replacement first, and restart the game to check whether the exception persists.
Do not treat it alone as evidence of the desync's cause. It can still interrupt
game logic or report generation, so check its context and any missing report data.

RimWorld 1.7 runs on CoreCLR, which has no Mono stack-tracing API, so this
build captures managed `System.Diagnostics.StackTrace` frames instead
(`Source/Client/Desyncs/ManagedStackTracing.cs`) on the simulation/main
thread, gated by the host's **Log desync traces** setting. The first 64
eligible events per multiplayer clock tick are fully captured; larger bursts
are deterministically sampled at power-of-two ordinals, so capture never
depends on elapsed time or machine speed — that would make the sampling
itself nondeterministic across peers. Retention keeps the first 4,096 and
latest 32,768 entries per opinion, plus bounded summaries; reports show
captured/skipped/evicted counts explicitly. Diagnostic transfers use managed
Zstandard with gzip fallback, explicit size limits, and fragmentation on both
host/server/joiner transfer legs.

Managed frame IDs and CoreCLR stack traces are diagnostic/local-only: JIT and
Harmony stacks can legitimately differ between peers even without a real
desync, so they are never used for cross-peer desync comparison — that
comparison uses RNG state instead. Stack capture or report failure must
never alter simulation state, and mixed builds/runtimes between peers are
not a valid test of anything. Protocol 61 requires all players to update
together. Standard saved desync ZIPs still contain readable text.

### Faction map-data mismatch (`[Faction map data]` warning)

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

### Performance Optimizer caches and determinism

A cache that can return something other than a fresh computation (a refresh-window
cache, a per-entity throttle) is hidden simulation state. It is deterministic only if
every peer cleared it at the same simulation tick *and* then made identical
simulation-context calls. Today the clear points are not synchronized:

- Performance Optimizer clears its caches on game load. The host's join-point reload
  clears the host's caches but not those of clients already connected (a third player
  joining), a client's mid-session map reload (`Server_MapResponse`) clears only that
  client's, and Multiplayer Compatibility's bridge skips the clear during a host
  autosave.
- Its refresh rates and enabled flags are per-machine mod settings. The host's
  `syncConfigs` setting offers the joiner the host's config at join; nothing re-checks
  it mid-session.
- A cache hit is only a bug if it differs from a fresh value, so compare before
  bypassing. Bypass stale-value caches in the simulation. Exact memoization keyed by
  all inputs, def-keyed lookup tables and UI-only caches are safe.

`CustomAddons/PerformanceOptimizerMultiplayerFix/README.md` lists what is bypassed and
why.

### Performance and profiling

The main clock can be constrained by frame time and/or the slowest player;
network estimates are distinct from map TPS. See `native/RenderProfiling.md`,
`native/TpsOptimizations.md`, and `Source/Client/Debug/RenderProfiler.cs` for
profiling tools and methodology (not fresh numbers — capture your own before
trusting any specific figures in those files). The opt-in raid-wait-interval
and floating-animal-movement-reuse optimizations live in
`CustomAddons/PerformanceOptimizerMultiplayerFix/` with user-facing
synchronized settings — check there before writing a new one.

#### Profiling gotcha

Profiler Harmony hooks (`Source/Client/Debug/RenderProfiler.cs`) may remain
**installed** even when not actively recording — their bodies check an
`Active` flag rather than being unpatched. Measure actual overhead before
assuming a profiler is free when idle, and avoid unpatch/repatch churn without
verifying UI/input and multiplayer behavior afterward.

## Mod boundaries

- **Never modify a Workshop mod's own files** (DLL or XML under `steamapps/workshop/content/294100/`), even to
  fix a compatibility problem. Implement the fix as a Harmony patch and/or reflection shim in one of our own
  custom mods.
- **Do not copy subscribed Workshop mods into the local `Mods/` folder.** Our intentional custom local mods are
  not copies of Workshop mods.
- Decompiling an installed Workshop DLL (e.g. `ilspycmd`, a local `dotnet tool`) to understand it before writing
  a patch is safe and encouraged.
- **Never create a new addon without the user's explicit sign-off.** Each one is another mod every player must
  install, order and keep in sync.
- **Where a fix goes** depends on *why* the bug happens, not on what the fix looks like. Ask in order and stop at
  the first yes: (1) it only breaks with more than one player faction → `MultifactionCompat/` (ideology state →
  `IdeologyFactionFix/`); (2) it patches Performance Optimizer's caches or hooks, a structural cache/threading
  mismatch, or a performance option → `PerformanceOptimizerMultiplayerFix/`; (3) one mod's patch against another
  is broken and an update from either side would fix it → `UpstreamCompatBridge/`; (4) a desync from one campaign
  mod → `Desynctegrator/`; (5) it would exist with one faction too and has no RNG/shared-state risk →
  `GameplayNiceties/`; otherwise propose a new addon and wait. This is a summary:
  [`docs/mod-boundaries.md`](docs/mod-boundaries.md) is authoritative, with examples, the bridge requirements, and
  how to patch another mod's own caching hook. Read it before placing a fix.

## Documentation and file hygiene

Docs and dead files have sprawled before (see git history around the `CustomAddons/` reorg). Apply these as you go:

- **Where new documentation goes:** an addon's behavior, limits and validation status → that addon's
  `README.md` (a new dated entry if it reads as a changelog), not a new file; a durable project-wide convention
  or architecture note → this file or `docs/`; a one-off investigation's findings → the conversation, a commit
  message or PR (or your memory, if you have one), **not** a new `.md` in the repo. If the user asks for a
  persisted record, ask where.
- **Fix every reference when you move, rename or delete something:** this file, `docs/`, each addon's
  `README.md`, and `.github/workflows/*.yml` path filters and build commands. A rename isn't finished until
  `grep -rln` for the old name (excluding `artifacts/`, `bin/`, `obj/`) comes back empty.
- **Ask first** before removing or restructuring a whole functional subsystem (a whole addon, `native/`'s
  Rust/Mono tracer, a CI workflow's actual job), or before assuming a file was deleted by accident rather than
  deliberately.
- The checklist for moving a fix between addons, and when a file can be removed without asking, are in
  [`docs/documentation-hygiene.md`](docs/documentation-hygiene.md).

## Custom addon mods

The campaign is multifaction: host and joiner each run their own player
faction, maps, ideology, quests, and alerts. Most addons exist because
vanilla/Workshop mods assume a single player faction. The recurring question is
"which faction/map is this for, and does it stay correct for a spectator or a
second player faction?" UI reads must not mutate shared simulation state.

**Read an addon's `README.md` before changing it**, and record behavior,
limitations, and validation status there rather than here. READMEs are
changelogs with a current-state summary on top; older entries and test
harness notes are 1.6-era history, so check current source when they
disagree. `CustomAddons/QuestFactionFix/` in a long-lived checkout is only
leftover `obj/`/`bin/` output from before the rename to `MultifactionCompat/`
and is safe to delete.

All paths below are under `CustomAddons/`.

| Directory | Covers |
| --- | --- |
| `MultifactionCompat/` | Anything that breaks only because there are several player factions: per-faction quest ownership, letters, alerts (vanilla or third-party, including display-only filtering of another colony's things), recruitment, **and all multiplayer fixes for the [LFS] UI Rethemed series** (Work, Schedule, Core, History, Quests, Relationships, Loading Screen; code in `Source/UIRethemed/`). UI Rethemed edits that go straight into saved state or per-machine settings are synced by the generic `StateSync` engine plus one `StateChannel` per piece of state; add new UI Rethemed fixes there, not as one-off patches elsewhere. Formerly `QuestFactionFix`; its saved types keep the legacy `MultiplayerQuestFactionFix` namespace (see `LegacySavedTypes.cs`) and must not be renamed |
| `IdeologyFactionFix/` | Per-faction followers, roles, rituals, tree memories (also `FollowerIndex.md`) |
| `PerformanceOptimizerMultiplayerFix/` | Everything that patches Performance Optimizer's own caches/hooks (sunlight, mood, mental-break, plant/social, hostility bypasses; role throttle guard), other structural cache/threading fixes (Endless Horizon reload cache, invisibility cache), and opt-in synchronized optimizations — no upstream fix to wait for |
| `GameplayNiceties/` | Small gameplay/notification-behavior fixes with no RNG/shared-state divergence risk that would exist even with one player faction — not performance, desync-prevention, or anything about which faction owns or sees something (that is `MultifactionCompat/`) |
| `ThreatPauseVotes/` | Per-faction pause votes on automatic pauses |
| `ColonyStorytellers/` | Per-faction storyteller and difficulty |
| `DryadHealingFix/` | Dryad healing-pod default. **Standalone by design** — no Multiplayer/faction dependency; keep it separate |
| `DesyncDiagnostics/` | Desync tracing and comparison tools; when and how to use, add and retire probes is in `docs/desync-investigation.md` |
| `Desynctegrator/` | Desync fixes for specific campaign mods (What's Today's Menu, Fertile Fields, Nice Bill Tab, Vanilla Events Expanded, Visual Tweaks, Dubs Bad Hygiene, Shoo, Tech Advancing) that are not Performance Optimizer, not upstream-fixable and not about faction ownership. Retains 1.5.x 1.6 binaries (incl. the old PO bypasses and a TV extension) that are not rebuilt |
| `UpstreamCompatBridge/` | Bridge-category fixes expected to be resolved by an upstream mod update (includes but isn't limited to WVC/Gene Assistant-specific ones: also Animals Logic, RealDining, Open The Windows, Doormats, VEF). **All Romance on the Rim multiplayer fixes live here** (`Source/RotR/`) — add new ones there, not to Desynctegrator or Multifaction Compatibility |
| `PonpecoMegaMod/` | The user's local mod collection; **gitignored** (`CustomAddons/.gitignore`), so absent from clones and worktrees. Not a wholesale Workshop copy; check its actual contents before changing anything near it |

A mod with no release folder at all for the current RimWorld version (check its
`steamapps/workshop/content/294100/<id>/` for the highest version directory —
e.g. Multiplayer Compatibility (`1629973374`) tops out at `1.6`, running on
that stale build via RimWorld's version-fallback loading) is a strong signal
that a broken patch against it is bridge-category: its hardcoded type names
and lambda ordinals are stale by definition, not bad luck, and any future
update adding real support for the current version is virtually certain to
revisit them.
