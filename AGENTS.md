# AGENTS.md

Guidance for working in this repository. This is a [heavily customized fork](https://github.com/angelajfisher/RWMultiplayer) of
[rwmt/Multiplayer](https://github.com/rwmt/Multiplayer), updated for 1.7.
The aim is a playable, responsive, **deterministic** multiplayer game with
actionable desync reports and minimal behavior changes. Performance work must
never trade away shared-simulation determinism.

`CLAUDE.md` is a symlink to this
file.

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
  mod's files (see Mod boundaries below).
- Multiplayer's 1.7 assemblies: `RimWorld/Mods/Multiplayer/1.7/AssembliesCustom/`.
  English strings: `RimWorld/Mods/Multiplayer/1.7/Languages/English/Keyed/Multiplayer.xml`.
- Game log: `~/Library/Application Support/Ludeon Studios/RimWorld by Ludeon Studios/Logs/Player.log`.
  It can be overwritten on the next game restart — read it promptly and check
  timestamps rather than assuming it covers the session you think it does.
- Multiplayer user data: `~/Library/Application Support/RimWorld/`. Profiles
  under `MpLogs/`, desync reports
  under `MpDesyncs/` — **only on the machine that actually desynced.** The host
  generally does not have the joiner's desync report; it has to be fetched
  from the joiner. Ask for the *newest desync ZIP*, not just a log, when
  diagnosing a desync — it contains local/host traces, metadata, and possibly
  a replay, none of which are visible from logs alone.
- Several Steam `.app` copies can coexist (e.g. a current build alongside old
  or special-purpose investigation copies). Resolve which `.app` and Steam
  launch configuration is actually in use before changing any of them.
  `RimWorld Multiplayer.app`, next to the normal `RimWorld.app`, is one of
  these: a separate ad-hoc-resigned copy created specifically for the
  keep-awake fix below, not a Workshop or vanilla artifact.

## Making changes

When making changes in this repo, ensure you follow these steps:

1. Before reading or writing code, pull the latest changes from the fork's dev branch.
2. Prompt the user and ask them whether you need to open a PR for the changes you plan to make.
3. If planning to open a PR, create a branch off of dev. Else, work directly on dev.
4. For making the changes themselves, see the "Build and validate" section below.
5. Once changes are made and the user signs off, immediately commit and push. Then, if applicable, open a PR.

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
3. Edit the `About.xml` to reflect updated dependencies and/or the description, as applicable.
2. Immediately copy the built DLL and its supporting files (`About/About.xml`, readme, etc.) into the live
   `~/Library/Application Support/Steam/steamapps/common/RimWorld/Mods/<ModName>`
   folder — don't wait to be asked, even if the game is running.

No other steps needed! Do not build separate artifacts to send to the other players unless explicitly requested.

## Keeping the Mac awake during multiplayer sessions

macOS independently throttles a backgrounded/unfocused process (App Nap)
and lets the display/system sleep, regardless of Unity's own
`Prefs.RunInBackground`/`Application.runInBackground` (patched in
`Source/Client/EarlyPatches/SettingsPatches.cs` and
`Source/Client/Session/MultiplayerSession.cs`'s `ReapplyPrefs`) - that
setting only stops Unity's own pause-on-focus-loss behavior, not the OS
from throttling/sleeping. A long join-point save/reload or desync wait can
stall while the window is minimized or occluded, and the whole system can
sleep mid-session, unless something else actively prevents it.

**The gotcha that makes this non-obvious**: RimWorld's own process
relaunches itself under a brand-new, detached PID during startup
(Steamworks/GPU init passes `-WaitForExitingPid=<old>` to the new
instance), and that relaunched process is reparented to `launchd` - it is
NOT a child of whatever launched the original one. So a `caffeinate`
assertion tied to the original process's lifetime (`exec caffeinate ...
RimWorld`, or anything else relying on process ancestry/exec-chaining) is
released the moment that first process exits for the relaunch - before the
actual long-running game session even starts. The fix is a background loop
that re-resolves the binary's current PID via `pgrep -f` and attaches an
independent `caffeinate -d -i -s -u -w <pid>` to it each time that PID
changes (`-w` waits on an arbitrary PID, no parent/child relationship
required), until no matching process remains. See
`artifacts/launch-rimworld-multiplayer.sh` for the working implementation.

**Host setup**: `artifacts/launch-rimworld-multiplayer.sh` is wired
directly into Steam's own Launch Options (`"<path>" %command%`) - edit it
in place; there is no separate install/copy step. It also re-asserts
`NSAppSleepDisabled` on `RimWorld Multiplayer.app`'s `Info.plist` every
launch, since Steam's own update/integrity checks can silently revert that
flag.

**Joiner setup**: `artifacts/RimWorld-Multiplayer-setup.zip` bundles an
installer (`Install RimWorld Multiplayer.command`) that does the
equivalent setup on a machine that doesn't have this repo. It deliberately
creates a **separate, ad-hoc re-signed copy** of `RimWorld.app`
(`RimWorld Multiplayer.app`, with a fresh Mach-O UUID per architecture)
rather than patching the player's real `RimWorld.app`'s `Info.plist` in
place - modifying an already-signed app bundle's `Info.plist` can
invalidate its code signature and trip Gatekeeper/Library Validation,
which editing a throwaway copy instead avoids entirely. Keep both files in
sync: if you fix something in one, apply the same fix to the other's
embedded wrapper script before resending it.

**After every Steam RimWorld update, rebuild the copy**:
`RimWorld Multiplayer.app` is a one-time clone, so Steam never updates it. A
stale copy runs an old game binary that can resolve `Data/` and `Mods/`
differently from the new build. 1.7.5041 moved the data root from beside the
`.app` (`RimWorld/Data`) to inside it (`RimWorld.app/Data`); the stale copy then
loaded no Core/DLC defs and black-screened at startup, with thousands of
`Could not find parent node named BuildingBase`-style errors and an empty
`RimWorld/Data` in `Player.log`. Quit the game and run
`./refresh-multiplayer-app.sh` (it refuses to run while
the game is open). It re-clones `RimWorld.app`, re-applies the plist/UUID/
ad-hoc-signing steps, adds a `Mods -> ../Mods` symlink inside the copy (the new
build looks for `Mods/` next to `Data/`), and moves the old copy to
`~/Library/Application Support/RimWorld-Multiplayer-app-backups/`. The joiner
needs the same rebuild, and both peers must run the same game build.
`artifacts/RimWorld-Multiplayer-setup.zip`'s installer predates the `Mods`
symlink and refuses to run over an existing copy, so it does not cover this.
If `Player.log`'s `Version:` line is older than `RimWorld.app/Version.txt`, this
is the first thing to check.

**For any future installer/wrapper of this kind** (not just this specific
fix): follow both patterns above rather than rediscovering them - make a
separate re-signed copy instead of touching a signed app bundle in place,
and track the target process by PID (`pgrep -f` + `caffeinate -w`) rather
than by process ancestry, since RimWorld's self-relaunch breaks any
ancestry-based approach. Also detect the Mac's actual CPU architecture
(`uname -m`) rather than hardcoding `arch -arm64` - that fails outright on
an Intel Mac.

**Saves stalling while the window is hidden is a separate, in-game cause.**
Keeping the Mac awake does not fix it. RimWorld 1.7 (the Waylith engine, not
Unity) keeps running updates for a hidden window but draws no GUI, and a
synchronous long event with a loading message waits until that message has
been drawn. `RunUndrawnLongEvents` in `Source/Client/Patches/LongEvents.cs`
releases that wait during multiplayer. `Rendering resumed after N s
minimized` in the log only means nothing was drawn (not necessarily
Dock-minimized, and not that the game was frozen).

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

- **Never modify a Workshop mod's own files** (DLL or XML under
  `steamapps/workshop/content/294100/`), even to fix a compatibility problem.
  Implement the fix as a Harmony patch and/or reflection shim living in one of
  our own custom mods instead.
- It's safe and encouraged to decompile an installed Workshop DLL (e.g. with `ilspycmd`, installed as a
  local `dotnet tool`) to understand its internals before writing a
  compatibility patch.
- **Choosing where a fix goes.** Ask these in order and stop at the first
  yes (the same list is in `CustomAddons/README.md`). Look at *why* the bug
  happens, not at what the fix looks like: a display-only patch, a tiny patch
  and a patch against a Workshop mod can each belong in any of these.
  1. **Does it only break because there is more than one player faction?**
     That is: a mod (or vanilla) iterates every map, pawn, quest, letter,
     alert or popup without asking whose it is, so one player sees or acts on
     another player faction's things. → `MultifactionCompat/`, including
     display-only ones (the "Orbital trader available" alert from We Had a
     Trader?, Triumphant Research's completion popup). Ideology-specific
     per-faction state → `IdeologyFactionFix/`. A *vanilla* alert that is not
     tied to quests or to a `MultifactionCompat` ownership helper goes in the
     core fork instead (`Source/Client/Alerts/`, `Source/Client/Patches/Alerts.cs`);
     third-party alerts always go to `MultifactionCompat/`.
  2. **Does it patch Performance Optimizer's own caches or hooks, fix a
     structural cache/threading mismatch with no upstream fix to wait for
     (a cache keyed by object identity that can't survive Multiplayer's
     save-reload-for-a-snapshot approach, a concurrency assumption that
     doesn't hold on CoreCLR), or add a performance option?** →
     `PerformanceOptimizerMultiplayerFix/`. Performance Optimizer bypasses
     (sunlight, mood, mental-break threshold, plant/social, hostility) all
     live there, not in Desynctegrator.
  3. **Is one mod's patch against another mod broken (a renamed/restructured
     type, a changed lambda ordinal, a stale API assumption) so that a
     routine update from either side would resolve it?** That's a
     **bridge-category fix** → `UpstreamCompatBridge/`, which must add its own
     `RequiresUpstreamFix` flag (or equivalent readiness check) wired into
     `BridgeMod`'s removal-notice gate in `BridgeNotice.cs`, matching
     `GeneAssistantCompatibility` and `AnimalBehaviourGizmoSyncFix`, so the
     bridge can tell you honestly when every problem it covers has actually
     been fixed upstream. All Romance on the Rim fixes go here regardless.
  4. **Is it a desync (shared ID, RNG, per-peer state) caused by one specific
     campaign mod, with none of the above applying?** → `Desynctegrator/`.
  5. **Would the problem exist with a single player faction too, with no
     RNG/shared-state divergence risk?** (a vanilla job-giver that doesn't
     path to wall-mounted furniture) → `GameplayNiceties/`. Being display-only
     does not make a fix a nicety.
  6. Otherwise a new addon *may* be warranted, but **never create one without
     the user's explicit sign-off**. Every addon is another mod each player
     must install, order and keep in sync, so avoid new ones wherever
     possible: first re-check steps 1-5 for the closest honest fit, and only
     when none fits, propose the new addon to the user (what it would hold,
     why no existing addon can, and the nearest candidate you rejected) and
     wait for approval. Don't force a fix into the nearest-sounding name, and
     don't stretch an addon's scope to fit it just because it is "also
     structural" or "also small".

  An optimization of an addon's *own* new code (e.g. `IdeologyFactionFix`'s
  `RoleTickOptimization` and `RenderFollowerCounts`, which only speed up the
  per-faction role logic that addon introduced) stays with that addon; step 2
  is about third-party mods' caches and standalone options. `DryadHealingFix/`
  is **standalone by design** (no Multiplayer or faction dependency, useful
  outside this campaign): never merge it into another addon or make it depend
  on one.
- **Do not copy subscribed Workshop mods into the local `Mods/` folder.** Our
  intentional custom local mods are not copies of Workshop mods.
- **Writing a patch that bypasses or neutralizes another mod's own caching
  hook** (e.g. `PerformanceOptimizerMultiplayerFix`'s `HostilityCachePatch`,
  `MoodCachePatch`, etc. against Performance Optimizer): patch that mod's own hook method directly
  (found via `AccessTools.TypeByName`, null-checked so it no-ops if the mod
  isn't installed) rather than re-competing for the same vanilla target it
  patches — that sidesteps Harmony's prefix/postfix chain-order entirely
  instead of depending on it. Add an explicit `priority = Priority.First`
  (or `Last` for a postfix/finalizer that must run after) regardless, and
  prefer deferring the actual check to `LongEventHandler.ExecuteWhenFinished`
  or later (game load, via a prefix on `Game.LoadGame`/`InitNewGame`) over
  running it directly in the `Mod` constructor. Done this way, the patch
  works correctly regardless of the other mod's position in the player's
  load order, so a `loadAfter` entry for it is documentation, not a
  correctness requirement — add one anyway for clarity, but don't treat its
  absence as a live bug on its own; verify by actually reading what the
  patch targets before assuming load order matters.
  The one kind of dependency that's a real, enforced requirement rather than
  documentation: patching another mod's own init-time state (a static field
  it sets during its constructor), as `InitCompatibilityRepair` does against
  Multiplayer Compatibility's optimizer bridge. That needs a real
  `loadBefore`/`loadAfter` and ideally a runtime self-check that logs
  clearly (not just fails silently) if the ordering is ever violated.

## Documentation and file hygiene

A past session let docs and dead files sprawl badly enough to need a
dedicated cleanup pass (see git history around the `CustomAddons/` reorg).
These rules exist to keep that from recurring — apply them as you go, not as
a separate cleanup step later.

**Where new documentation goes:**
- An addon's own behavior, limitations, and validation status → that addon's
  `README.md` (`CustomAddons/<name>/README.md`), as a new dated/versioned
  entry if it already reads as a changelog — not a new standalone file next
  to it.
- A durable, project-wide convention, architecture note, or decision rule
  (how the join-point pipeline is ordered, which addon a new fix belongs in,
  a recurring gotcha) → this file.
- A one-off investigation's findings (a specific capture, a specific
  timestamped log analysis, numbers from one session) → report it in the
  conversation or save it to memory if durable; **do not** write it to a new
  `.md` file in the repo=. If the user explicitly asks for a persisted investigation
  record, ask where they want it rather than defaulting to a new top-level
  file.

**Keeping docs from going stale in the first place:** when you move, rename,
or delete something, fix every reference to it in the same change — this
file, each addon's `README.md`, and `.github/workflows/*.yml` path filters
and build commands. A rename isn't finished until `grep -rln` for the old
name (excluding `artifacts/`, `bin/`, `obj/`) comes back empty.

**Checklist when a fix moves between addons or an addon's scope changes.**
These are the places that silently drift, so update all of them in the same
change (an audit on 2026-12-19 found each of them stale at least once):

1. Both addons' `README.md` (a "moved to/from" note in each, and the old
   addon's description of itself), `About/About.xml` (`modVersion`,
   `description`, and `loadAfter`/`loadAfterByVersion` entries for mods the
   addon no longer, or newly, patches), and the version in the README title.
2. `CustomAddons/README.md` (the table and the placement list) and this
   file's addon table and placement rules.
3. `.github/workflows/*.yml`: path filters, the build loop in `pr-check.yml`
   (it builds `MultifactionCompat IdeologyFactionFix PerformanceOptimizerMultiplayerFix
   DryadHealingFix ThreatPauseVotes ColonyStorytellers GameplayNiceties`;
   `Desynctegrator`, `UpstreamCompatBridge` and `DesyncDiagnostics` are not
   built by CI), and the packaging steps, which must copy `1.7/` and
   `LoadFolders.xml` (builds no longer write a top-level `Assemblies/`).
4. Code comments, other addons' READMEs and `AGENTS.md` examples that name the
   moved class (`grep -rn` the class name; this file's cache-bypass example
   named Desynctegrator's classes after they had moved).
5. Build every touched addon and install each to the live `Mods/` folder.
   Both players must update every touched addon together; a fix that moved
   between two addons is patched twice, or not at all, if only one is updated.
6. Not-rebuilt binaries: Desynctegrator's retained 1.6 DLLs still contain
   what was moved out of its 1.7 build; say so in its README instead of
   assuming the two builds match.

**When you can remove a file without asking:** it's unreferenced anywhere
else in the repo (`grep -rln` for its name/path turns up nothing beyond
itself), *and* it's either explicitly stale by its own content (predates a
since-superseded version, documents a protocol/approach the current code no
longer uses) or clearly generated/duplicate build output sitting somewhere
it shouldn't.

**When to ask first:** removing or restructuring a whole functional
subsystem (a whole addon, `native/`'s Rust/Mono tracer, a CI workflow's
actual job rather than a stale step inside it) — even if it looks unused
from the repo alone, it may still be load-bearing for something outside the
repo (an older game version, a workflow only triggered manually). Also ask
before assuming a file was accidentally deleted during a reorg rather than
deliberately — "it's recoverable" doesn't mean "it should be recovered."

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
| `DesyncDiagnostics/` | Desync tracing and comparison tools |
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

- Diagnostics must cover the relevant class of entities, not a single hardcoded pawn or object ID. Keep capture bounded with deterministic limits, and record entity IDs in each row for comparison.

- When desyncs make the game hard to play, plan one bounded capture that checks
  several plausible causes across the full save/rejoin and simulation path.
  Minimize peer restarts and requests for another trace; include enough state
  to tell an earlier divergence from its later RNG symptom. Keep diagnostic
  reads local-only and avoid changing shared simulation behavior.
- Separate real cost from measurement noise before presenting a finding — e.g.
  don't attribute a timing delay to one factor (like a minimized window)
  without checking whether the same delay also shows up when that factor isn't
  present.
- Don't conflate similarly-named but unrelated concepts across mods (e.g. a
  third-party mod's own internal "desync" diagnostic vs. Multiplayer's actual
  network desync) without checking source — verify against the actual code or
  logs rather than assuming from a log string or name.
- Managed CoreCLR stack traces are diagnostic/local-only (see README.md's
  "Custom desync diagnostics" section) — don't propose stack-hash-based
  cross-peer comparisons as a fix.
