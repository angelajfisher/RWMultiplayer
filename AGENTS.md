# AGENTS.md

Guidance for working in this repository: a [heavily customized fork](https://github.com/angelajfisher/RWMultiplayer)
of [rwmt/Multiplayer](https://github.com/rwmt/Multiplayer), updated for RimWorld 1.7. It serves one campaign, played
by a host and a joiner on Macs (Apple Silicon), where each player runs their own faction in the same game
("multifaction"). The aim is a playable, responsive, **deterministic** multiplayer game with actionable desync
reports and minimal behavior changes. Performance work must never trade away shared-simulation determinism.

`CLAUDE.md` is a symlink to this file.

## The goal: fix it in code

When you investigate a desync, slowness, or any "find the cause" task, **the deliverable is a fix in code, not
a diagnosis.** Logs, reports and diagnostics are how you get there. Work with the fix in mind from the first
step:

1. **Start from the end.** Decide early what kind of change would resolve it (the core fork, an addon per
   "Mod boundaries", or a Harmony patch) and collect only the evidence that decides between
   candidate fixes.
2. **Finish with the fix.** Implement it, test it as far as you can without a live game (a test that fails
   before and passes after in `Source/Tests`, a clean 1.7 build), and take it through "Making changes". Do not
   stop at "here is what I found".
3. **If you cannot fix it yet, say exactly why:** the evidence still missing, the smallest instrumentation that
   would produce it (see `docs/desync-investigation.md`), and the one question that unblocks you. That is a
   stage of the work, not a finished report.
4. **Do not ship a guess as the fix.** Name the mechanism your change removes, state your confidence, and say
   how a live session will confirm it. Never trade determinism for speed or for a smaller diff.

## Start here by task

- **A desync ("check the latest desync", "find the cause and fix")**: [`docs/desync-investigation.md`](docs/desync-investigation.md)
  (the method, what to collect, how to read a desync ZIP and how traces are captured, when and how to use
  `DesyncDiagnostics`).
- **Slow joins, TPS, or an optimization idea**: "Join-point pipeline", "Performance Optimizer caches and
  determinism", then "Rules for diagnostics and performance work" in [`docs/desync-investigation.md`](docs/desync-investigation.md).
- **A mod conflict, or where a fix belongs**: "Mod boundaries" → "Choosing where a fix goes".
- **Building, installing or committing**: "Making changes" and "Build and validate".
- **Mac sleeping, or a black screen after a Steam update**: [`docs/mac-keep-awake.md`](docs/mac-keep-awake.md).

## Investigation discipline

Work in this order, always serving "The goal: fix it in code". The full method is in
[`docs/desync-investigation.md`](docs/desync-investigation.md).

- Evidence from every peer first: read this machine's files yourself, request only the other player's.
- State the symptom in numbers, and find the **first** divergence, not the loudest symptom.
- Ask what is different about the failing peer's path, and walk the code backward from the symptom.
- Check history and decompiled code before guessing; keep a proven / candidate / untested ledger.
- Write a failing test first when the logic is testable without the game, then the smallest root-cause fix.
- Report numbers, confidence and the fix (or exactly what blocks it).

Standing rules for diagnostics: cover a class of entities, never one hardcoded id; bound capture with
deterministic limits; keep reads local-only and never change shared simulation behavior; separate real cost from
measurement noise; don't conflate similar names across mods. Managed CoreCLR stack traces (and a differing stack
depth or `Hash`) are diagnostic-only; cross-peer comparison uses RNG state.

## Making changes

1. Before reading or writing code, `git fetch` and base your work on `origin/dev` (the local `dev` can lag it;
   check `git log -1 origin/dev`).
2. Ask the user whether to open a PR for the changes you plan to make.
3. If opening a PR, branch off `origin/dev`; otherwise work on `dev`. In an isolated worktree `dev` is usually
   checked out by the main checkout, so commit on the worktree's branch and push it to `dev`
   (`git push origin HEAD:dev`) only when the user has told you to. Create worktrees from the main checkout, not
   from inside another worktree.
4. Build and validate (below).
5. Once the user signs off, immediately commit and push, then open a PR if applicable. If the user says to hold,
   commit locally only and say so.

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

Tests: the same command with `test Source/Tests/Tests.csproj` (CI runs it too). A run rewrites a few
`*.verified.txt` snapshots because gzip bytes are not byte-stable; discard those changes.

**In a git worktree** the gitignored `artifacts/` and `1.7/AssembliesCustom` are missing. Call the main
checkout's `artifacts/tooling/dotnet/dotnet` by absolute path (find the main checkout with `git worktree list`),
with `DOTNET_CLI_HOME` and `NUGET_PACKAGES` pointing into its `artifacts/tooling/`. Addon builds also need the main
checkout's `1.7/AssembliesCustom` symlinked in; a core build writes its own copy there, so don't build core while
it is symlinked.

**Build → install is one motion.** After any source change:
1. Build with `-c Release` and confirm **0 errors** before claiming a fix works.
2. Edit the `About.xml` to reflect updated dependencies and/or the description, as applicable.
3. Immediately copy the built files into the live
   `~/Library/Application Support/Steam/steamapps/common/RimWorld/Mods/` folder; don't wait to be asked, even if
   the game is running, unless the user has said to hold the install. Addons: the DLL from
   `CustomAddons/<name>/1.7/Assemblies/` plus `About/About.xml`, the README and `LoadFolders.xml`, into
   `Mods/<name>/`. Core: `Multiplayer.dll`, `MultiplayerCommon.dll` and their `.pdb`s from `1.7/AssembliesCustom/`
   into `Mods/Multiplayer/1.7/AssembliesCustom/`. `cmp` the result. **Do not create backup copies**
   (`*.bak-*`, `*.backup-*`, timestamp-suffixed files) of the files you replace, in `Mods/` or anywhere else: git
   history is the fallback if a change goes wrong, and hundreds of stale backups piled up before. If you find
   backup files in an installed mod, delete them. Copy onto a running game's DLL via a temp file in the same
   folder plus `mv`, never an in-place `cp`. A running game may log misleading `BadImageFormatException`s until
   restarted.

Do not build separate artifacts for the other players unless explicitly requested. Both peers must run the same
build for any multiplayer test: mixed builds or runtimes between peers are not a valid test of anything.

## Repository layout

- `Source/Client/`, `Source/Common/`, `Source/Tests/`: the Multiplayer mod. `Source/Directory.Build.props` sets
  `RimWorldVersion`; 1.7 uses `net10.0` and the `RW17` define.
- **Source map.** `Source/Client/`: `AsyncTime/` (per-map and world clocks), `Saving/` (save, reload, the
  join-point snapshot), `Desyncs/` (RNG/stack tracing, desync reports), `Factions/` (multifaction context and
  per-faction data), `Syncing/` (the command/sync serialization system), `Networking/` (client connection states,
  hosting, join data), `Patches/` and `EarlyPatches/` (Harmony patches to vanilla), `Comp/` (game, world and map
  components), `Session/`, `Persistent/` (multi-step sessions such as caravan forming), `Settings/`, `UI/` and
  `Windows/`, `Debug/`. `Source/Common/` is the server and wire layer (`MultiplayerServer`, `WorldData`,
  `CommandHandler`, `Networking/`).
- `Source/Common/Version.cs`: the wire protocol version. Bump it on any packet-layout change; both peers must
  then run matching builds.
- `Languages/` is a **git submodule** (`rwmt/Multiplayer-Locale`); check its status separately when committing
  or packaging. Fork-specific translations live in `LanguageOverrides/` and are applied by
  `./apply-language-overrides.sh`. Run it after cloning and after any `git submodule update` touching
  `Languages/`, which resets the submodule and silently drops them. Retire the script if the locale repo ever
  gets its own personal fork and the additions move there.
- `CustomAddons/`: every custom addon mod; the index is [`CustomAddons/README.md`](CustomAddons/README.md).
  **Read an addon's `README.md` before changing it** and keep it current (see "Documentation and file hygiene"
  for how; older entries and test notes are 1.6-era, so check current source when they disagree). Most addons exist because vanilla and Workshop mods assume one player
  faction: ask "which faction/map is this for, and does it stay correct for a spectator (a hidden player faction) or a
  second faction?",
  and never let UI reads mutate shared simulation state. Where a fix belongs: "Mod boundaries".
  `CustomAddons/QuestFactionFix/` in a long-lived checkout is leftover `obj/`/`bin/` output from before the rename
  to `MultifactionCompat/` and is safe to delete.
- `artifacts/` is gitignored local tooling, isolated build copies and distribution zips, not a source of truth.
  Two files in it are load-bearing: `artifacts/launch-rimworld-multiplayer.sh` (the host's live Steam
  launch-option wrapper, edited in place) and `artifacts/RimWorld-Multiplayer-setup.zip` (the joiner's installer
  bundle). Don't delete either in a cleanup; see [`docs/mac-keep-awake.md`](docs/mac-keep-awake.md).
- `/1.7/AssembliesCustom` and `/1.7/Assemblies` (gitignored; 1.6 uses `/AssembliesCustom` and `/Assemblies` at
  the repo root) are needed, not clutter: each `CustomAddons/<addon>/Directory.Build.props` resolves
  `MpAssembliesPath` against them to find `Multiplayer.dll` and `MultiplayerCommon.dll`.
- `native/` documents the historical 1.6 Mono/macOS stack tracer and profiling notes; it does not describe 1.7
  (CoreCLR).

## Installed game, logs, and data locations

Host Steam root: `~/Library/Application Support/Steam/steamapps/common/RimWorld/`.

- Live mods install under `RimWorld/Mods/`. Workshop mods live separately under
  `~/Library/Application Support/Steam/steamapps/workshop/content/294100/`; never copy one into `Mods/` or edit
  its files (see "Mod boundaries").
- Multiplayer's 1.7 assemblies: `RimWorld/Mods/Multiplayer/1.7/AssembliesCustom/`. English strings:
  `RimWorld/Mods/Multiplayer/1.7/Languages/English/Keyed/Multiplayer.xml`.
- Game log: `~/Library/Application Support/Ludeon Studios/RimWorld by Ludeon Studios/Logs/Player.log`. It can be
  overwritten on the next game restart, so read it promptly and check its timestamps.
- Multiplayer user data: `~/Library/Application Support/RimWorld/`, with profiles and per-session logs
  (`PoShadow-*.log`) in `MpLogs/` and desync ZIPs in `MpDesyncs/`, **only on the machine that desynced** (the host usually has none; request the joiner's). Always
  use the newest ZIP, not just a log: it holds both peers' traces, metadata and possibly a replay. How to find,
  request and read them: [`docs/desync-investigation.md`](docs/desync-investigation.md).
- **Current multiplayer saves** are the replay ZIPs in `~/Library/Application Support/RimWorld/MpReplays/`
  (`Autosave-N.zip`, named saves such as `Jelli's game.zip`). Each holds `world/000_save` (plain XML, BOM, no
  compression), `maps/000_<id>_save`, the `*_cmds` command logs and `info`. Unzip into a new empty directory and
  read the XML there. `RimWorld/Saves/` there holds only older 1.6-era `.rws` files with no quest data; don't use
  it as the current state. Check file times: the newest autosave is not always the latest game.
- Several Steam `.app` copies can coexist (current, old, special-purpose). Resolve which `.app` and Steam launch
  configuration is in use before changing any. `RimWorld Multiplayer.app`, next to `RimWorld.app`, is a separate
  ad-hoc-resigned copy made for the keep-awake fix ([`docs/mac-keep-awake.md`](docs/mac-keep-awake.md)), not a
  Workshop or vanilla artifact. Steam never updates it: after every RimWorld update, quit the game and run
  `./refresh-multiplayer-app.sh` on both machines, or a stale copy black-screens at startup.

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

**The host's startup upload counts as a join point for the cooldown.** `HandleWorldDataUpload` records it with
`WorldData.MarkWorldDataCurrent`, so a non-forced join request (`TryStartJoinPointCreation`, a 30 `workTicks`
cooldown) is skipped while the host has not ticked since; the joiner gets the startup snapshot plus the commands
recorded since (`worldData.mapCmds`). Forced requests (desync, explicit save, `/joinpoint`) still create one, and
paused time does not expire the cooldown because `workTicks` counts only ticks where something progressed.

When a join point feels slow, break the `[Join point timing]` log lines down by
phase before guessing at a cause — `save`, `reload`, `state restoration`,
`snapshot`, `redraw`, and the upload lines are all logged separately, and the
dominant cost is not always the same one each time. Also check for `Rendering
resumed after N s minimized` lines near the same timestamps — time spent with
the host window minimized/backgrounded shows up as main-thread stalls in this
pipeline and is a confound, not a pipeline cost, when comparing timings.

### Faction map-data mismatch (`[Faction map data]` warning)

Each map keeps one manager set per player faction, and `SetFaction` points the live fields at one of them; between
ticks and commands they must be the **local** player's. `LocalFactionMapData` restores them each frame and logs
`[Faction map data]` as a safety net; the root cause is **not yet found**. If that warning appears in a log, follow
[`docs/faction-map-data.md`](docs/faction-map-data.md), and copy `Player.log` before relaunching.

### Performance Optimizer caches and determinism

Performance Optimizer (PO) is a third-party Workshop mod (`taranchuk.performanceoptimizer`) that caches and
throttles many calls. A cache that can return something other than a fresh computation (a refresh-window cache,
a per-entity throttle) is hidden simulation state. It is deterministic only if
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

The main clock can be constrained by frame time and/or the slowest player; network estimates are distinct from map
TPS. See `native/RenderProfiling.md`, `native/TpsOptimizations.md` and `Source/Client/Debug/RenderProfiler.cs` for
tools and methodology (not fresh numbers: capture your own). Profiler Harmony hooks stay **installed** when not
recording (their bodies check an `Active` flag), so measure their idle overhead before assuming it is free, and
verify UI/input and multiplayer behavior after any unpatch/repatch. The opt-in raid-wait and
floating-animal-movement optimizations live in `CustomAddons/PerformanceOptimizerMultiplayerFix/` with synchronized
settings; check there before writing a new one.

## Mod boundaries

- **Never modify a Workshop mod's own files** (DLL or XML under `steamapps/workshop/content/294100/`), even to fix
  a compatibility problem: implement the fix as a Harmony patch and/or reflection shim in one of our own custom
  mods. Decompiling an installed Workshop DLL first (e.g. `ilspycmd`, a local `dotnet tool`) is safe and encouraged.
- **Do not copy subscribed Workshop mods into the local `Mods/` folder.** Our custom local mods are not copies of
  Workshop mods.
- **Choosing where a fix goes.** Ask in order and stop at the first yes. Look at *why* the bug happens, not at what the fix looks like: a
  display-only patch, a tiny patch and a patch against a Workshop mod can each belong in any of these.
  1. **Does it only break because there is more than one player faction?** (a mod or vanilla iterates every map,
     pawn, quest, letter, alert or popup without asking whose it is, so one player sees or acts on another
     faction's things) → `MultifactionCompat/`, including display-only ones (the "Orbital trader available" alert
     from We Had a Trader?, Triumphant Research's completion popup). Ideology-specific per-faction state →
     `IdeologyFactionFix/`. A *vanilla* alert not tied to quests or to a `MultifactionCompat` ownership helper goes
     in the core fork (`Source/Client/Alerts/`, `Source/Client/Patches/Alerts.cs`); third-party alerts always go to
     `MultifactionCompat/`.
  2. **Does it patch Performance Optimizer's own caches or hooks, fix a structural cache/threading mismatch with no
     upstream fix to wait for (an identity-keyed cache that can't survive the save-reload-for-a-snapshot approach,
     a concurrency assumption that fails on CoreCLR), or add a performance option?** →
     `PerformanceOptimizerMultiplayerFix/`. Performance Optimizer bypasses (sunlight, mood, mental-break
     threshold, plant/social, hostility, IsForbidden) all live there, not in Desynctegrator.
  3. **Is one mod's patch against another mod broken (a renamed or restructured type, a changed lambda ordinal, a
     stale API assumption) so that a routine update from either side would resolve it?** That is a
     **bridge-category fix** → `UpstreamCompatBridge/`, which must add its own `RequiresUpstreamFix` flag (or
     equivalent readiness check) wired into `BridgeMod`'s removal-notice gate in `BridgeNotice.cs`, matching
     `GeneAssistantCompatibility` and `AnimalBehaviourGizmoSyncFix`, so the bridge can say honestly when
     everything it covers is fixed upstream. All Romance on the Rim fixes go here regardless.
  4. **Is it a desync (shared ID, RNG, per-peer state) caused by one specific campaign mod, with none of the above
     applying?** → `Desynctegrator/`.
  5. **Would it exist with a single player faction too, with no RNG/shared-state divergence risk?** (a vanilla
     job-giver that doesn't path to wall-mounted furniture) → `GameplayNiceties/`. Being display-only does not
     make a fix a nicety.
  6. Otherwise a new addon *may* be warranted, but **never create one without the user's explicit sign-off**: each
     is another mod every player must install, order and keep in sync. Re-check 1-5 for the closest honest fit;
     only when none fits, propose it (what it would hold, why no existing addon can, the nearest candidate you
     rejected) and wait for approval. Don't force a fix into the nearest-sounding name or stretch an addon's scope
     because it is "also structural" or "also small".

  An optimization of an addon's *own* new code (e.g. `IdeologyFactionFix`'s `RoleTickOptimization` and
  `RenderFollowerCounts`) stays with that addon; step 2 is about third-party mods' caches and standalone options.
  `DryadHealingFix/` is **standalone by design** (no Multiplayer or faction dependency): never merge it into
  another addon or make it depend on one.
- **Bypassing another mod's own caching hook** (e.g. `PerformanceOptimizerMultiplayerFix`'s `HostilityCachePatch`
  against Performance Optimizer): patch that mod's hook method directly (found via `AccessTools.TypeByName`,
  null-checked so it no-ops when the mod is absent) instead of competing for the vanilla target it patches, which
  sidesteps Harmony's chain order. Still set an explicit `priority` (`Priority.First`, or `Last` for a
  postfix/finalizer that must run after), and defer the check to `LongEventHandler.ExecuteWhenFinished` or a prefix
  on `Game.LoadGame`/`InitNewGame`, not the `Mod` constructor. Done this way load order doesn't matter, so a
  `loadAfter` entry is documentation (add one anyway; a missing one isn't a bug until you've read what the patch
  targets). The exception is patching another mod's init-time state (a static field it sets in its constructor), as
  `InitCompatibilityRepair` does against Multiplayer Compatibility's optimizer bridge: that needs a real
  `loadBefore`/`loadAfter` and a runtime self-check that logs clearly if the order is violated.
- **A mod with no release folder for the current RimWorld version** (check the highest version directory under
  `steamapps/workshop/content/294100/<id>/`; Multiplayer Compatibility, `1629973374`, tops out at `1.6` and runs on
  RimWorld's version fallback) is a strong sign a broken patch against it is bridge-category: its type names and
  lambda ordinals are stale by definition, and real support for the current version will likely revisit them.

## Documentation and file hygiene

Docs and dead files have sprawled before (see git history around the `CustomAddons/` reorg). Apply these as you go:

- **Where new documentation goes:** an addon's behavior, limits and validation status → that addon's
  `README.md`, not a new file; a durable project-wide convention
  or architecture note → this file or `docs/`; a one-off investigation's findings → the conversation, a commit
  message or PR (or your memory, if you have one), **not** a new `.md` in the repo. If the user asks for a
  persisted record, ask where.
- **Keep addon READMEs concise.** Lead with a current-state summary (what it does, limits, validation status).
  Do not add a `Version x.y.z` entry for every version bump; fold changes into the summary. A short "What's new in
  this version" note for the latest version only is welcome, and is replaced (not appended to) on the next bump.
  Keep a dated history entry only for a change a future reader needs the reasoning for. Version numbers live in
  `About.xml` and the csproj, and the git log is the full changelog.
- **Fix every reference when you move, rename or delete something:** this file, `docs/`, each addon's
  `README.md`, and `.github/workflows/*.yml` path filters and build commands. A rename isn't finished until
  `grep -rln` for the old name (excluding `artifacts/`, `bin/`, `obj/`) comes back empty.
- **Ask first** before removing or restructuring a whole functional subsystem (a whole addon, `native/`'s
  Rust/Mono tracer, a CI workflow's actual job), or before assuming a file was deleted by accident rather than
  deliberately.
- The checklist for moving a fix between addons, and when a file can be removed without asking, are in
  [`docs/documentation-hygiene.md`](docs/documentation-hygiene.md).
