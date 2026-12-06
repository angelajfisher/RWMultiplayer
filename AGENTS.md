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
- `CustomAddons/` holds every custom addon mod, each with its own `Source/`
  and `Directory.Build.props` — see the table below.
- `artifacts/` is gitignored: local build tooling (`artifacts/tooling/dotnet`,
  `artifacts/tooling/nuget`), an isolated build copy
  (`artifacts/rimworld-1.7-port/`), and packaged distribution zips. Not a source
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
  `MultiplayerCommon.dll` at build time. If they're missing or empty, every
  1.7 addon build fails with `CS0246`/`CS0234` "type or namespace not found"
  errors that look unrelated to this directory. Repopulate from the live
  install (`~/Library/.../Mods/Multiplayer/1.7/AssembliesCustom/` and
  `.../1.7/Assemblies/`) rather than deleting them if they look stale or
  empty.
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
  under `MpLogs/`, replay/save snapshots under `MpReplays/`, desync reports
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

**For any future installer/wrapper of this kind** (not just this specific
fix): follow both patterns above rather than rediscovering them - make a
separate re-signed copy instead of touching a signed app bundle in place,
and track the target process by PID (`pgrep -f` + `caffeinate -w`) rather
than by process ancestry, since RimWorld's self-relaunch breaks any
ancestry-based approach. Also detect the Mac's actual CPU architecture
(`uname -m`) rather than hardcoding `arch -arm64` - that fails outright on
an Intel Mac.

## Build and validate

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
3. Bump the mod version, and the description if applicable, in the `About.xml`.
2. Immediately copy the built DLL and its supporting files (`About/About.xml`, readme, etc.) into the live
   `~/Library/Application Support/Steam/steamapps/common/RimWorld/Mods/<ModName>`
   folder — don't wait to be asked, even if the game is running.

No other steps needed! Do not build separate artifacts to send to the other players unless explicitly requested.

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

### Profiling gotcha

Profiler Harmony hooks (`Source/Client/Debug/RenderProfiler.cs`) may remain
**installed** even when not actively recording — their bodies check an
`Active` flag rather than being unpatched. Measure actual overhead before
assuming a profiler is free when idle, and avoid unpatch/repatch churn without
verifying UI/input and multiplayer behavior afterward.

### Performance and profiling

The main clock can be constrained by frame time and/or the slowest player;
network estimates are distinct from map TPS. See `native/RenderProfiling.md`,
`native/TpsOptimizations.md`, and `Source/Client/Debug/RenderProfiler.cs` for
profiling tools and methodology (not fresh numbers — capture your own before
trusting any specific figures in those files). The opt-in raid-wait-interval
and floating-animal-movement-reuse optimizations live in
`CustomAddons/PerformanceOptimizerMultiplayerFix/` with user-facing
synchronized settings — check there before writing a new one.

## Mod boundaries

- **Never modify a Workshop mod's own files** (DLL or XML under
  `steamapps/workshop/content/294100/`), even to fix a compatibility problem.
  Implement the fix as a Harmony patch and/or reflection shim living in one of
  our own custom mods instead.
- It's safe and encouraged to decompile an installed Workshop DLL (e.g. with `ilspycmd`, installed as a
  local `dotnet tool`) to understand its internals before writing a
  compatibility patch.
- **Choosing where a new third-party-compatibility patch goes** turns on one
  question: is this expected to go away on its own once some other mod ships
  an update? That's a **bridge-category fix** — one mod's patch against
  another mod is broken (a renamed/restructured type, a changed lambda
  ordinal, a stale API assumption) but the two mods are not fundamentally
  incompatible, so a routine update from either side would resolve it. These
  go in `CustomAddons/UpstreamCompatBridge/`, and should add their own
  `RequiresUpstreamFix` flag (or equivalent readiness check) wired into
  `BridgeMod`'s removal-notice gate in `BridgeNotice.cs`, matching
  `GeneAssistantCompatibility` and `AnimalBehaviourGizmoSyncFix` — so the
  bridge can tell you honestly when every problem it covers has actually been
  fixed upstream, not just this one.
  Otherwise, if the fix compensates for a **structural** mismatch that no
  ordinary update would resolve (e.g. a cache keyed by object identity that
  can't survive Multiplayer's save-reload-for-a-snapshot approach, or a
  concurrency assumption that doesn't hold on CoreCLR), there's no upstream
  fix to wait for. If it's also actually performance-related, default to
  `CustomAddons/PerformanceOptimizerMultiplayerFix/` — but don't stretch that
  mod's scope to cover a plain gameplay-behavior or notification quirk with
  no RNG/shared-state divergence risk just because it's also "structural";
  that goes in `CustomAddons/GameplayNiceties/` instead (e.g. a vanilla
  job-giver that doesn't path to wall-mounted furniture). If a fix doesn't
  fit any existing addon, that's a legitimate sign a new one is warranted —
  don't force it into the nearest-sounding name.
- **Do not copy subscribed Workshop mods into the local `Mods/` folder.** Our
  intentional custom local mods are not copies of Workshop mods.
- **Writing a patch that bypasses or neutralizes another mod's own caching
  hook** (e.g. Desynctegrator's `HostilityCachePatch`, `MoodCachePatch`, etc.
  against Performance Optimizer): patch that mod's own hook method directly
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
  `.md` file in the repo. A standalone doc full of one session's specific
  numbers is exactly what had to get cleaned up here — if a finding doesn't
  generalize past the session that produced it, it doesn't belong in a
  tracked file. If the user explicitly asks for a persisted investigation
  record, ask where they want it rather than defaulting to a new top-level
  file.

**Keeping docs from going stale in the first place:** when you move, rename,
or delete something, fix every reference to it in the same change — this
file, each addon's `README.md`, and `.github/workflows/*.yml` path filters
and build commands. A rename isn't finished until `grep -rln` for the old
name (excluding `artifacts/`, `bin/`, `obj/`) comes back empty. This is what
broke in the `CustomAddons/` reorg: addon mods moved, but the CI workflows'
path filters and `AGENTS.md` kept the old top-level paths until the cleanup
pass caught it.

**When you can remove a file without asking:** it's unreferenced anywhere
else in the repo (`grep -rln` for its name/path turns up nothing beyond
itself), *and* it's either explicitly stale by its own content (predates a
since-superseded version, documents a protocol/approach the current code no
longer uses) or clearly generated/duplicate build output sitting somewhere
it shouldn't (check `.gitignore` coverage first — fix the pattern if it
should have caught it, per the `CustomAddons/.gitignore` inline-comment bug).

**When to ask first:** removing or restructuring a whole functional
subsystem (a whole addon, `native/`'s Rust/Mono tracer, a CI workflow's
actual job rather than a stale step inside it) — even if it looks unused
from the repo alone, it may still be load-bearing for something outside the
repo (an older game version, a workflow only triggered manually). Also ask
before assuming a file was accidentally deleted during a reorg rather than
deliberately — check `git log` for the last commit touching it and compare
against any copy that might exist elsewhere (e.g. under `artifacts/`) before
restoring anything; confirm with the user either way once you've found the
evidence, since "it's recoverable" doesn't mean "it should be recovered."

## Custom addon mods

The campaign is multifaction: host and joiner each run their own player
faction, maps, ideology, quests, and alerts. Most addons exist because
vanilla/Workshop mods assume a single player faction. The recurring question is
"which faction/map is this for, and does it stay correct for a spectator or a
second player faction?" UI reads must not mutate shared simulation state.

**Read an addon's `README.md` before changing it**, and record behavior,
limitations, and validation status there rather than here. Some READMEs still
describe 1.6 or open with version history; check current source when they
disagree.

All paths below are under `CustomAddons/`.

| Directory | Covers |
| --- | --- |
| `QuestFactionFix/` | Per-faction quest ownership, letters, alerts, recruitment |
| `IdeologyFactionFix/` | Per-faction followers, roles, rituals, tree memories (also `FollowerIndex.md`) |
| `PerformanceOptimizerMultiplayerFix/` | Structural third-party-compatibility fixes and opt-in optimizations (no upstream fix to wait for) |
| `GameplayNiceties/` | Small gameplay/notification-behavior fixes with no RNG/shared-state divergence risk — not performance, desync-prevention, or faction-scoping of gameplay state (display-only faction filtering of another mod's notifications belongs here) |
| `ThreatPauseVotes/` | Per-faction pause votes on automatic pauses |
| `ColonyStorytellers/` | Per-faction storyteller and difficulty |
| `DryadHealingFix/` | Dryad healing-pod default |
| `DesyncDiagnostics/` | Desync tracing and comparison tools |
| `Desynctegrator/` | Campaign mod compatibility fixes |
| `UpstreamCompatBridge/` | Bridge-category fixes expected to be resolved by an upstream mod update (includes but isn't limited to WVC/Gene Assistant-specific ones) |
| `PonpecoMegaMod/` | The user's local mod collection; not a wholesale Workshop copy, check its actual contents before changing anything near it |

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

## Known cross-cutting issues (not yet fixed)

These are real, observed, but not yet resolved — worth knowing so they aren't
mistaken for symptoms of whatever you're currently investigating:

- **RimHUD** initializes twice (`RimHUD.JaxeMod` and `RimHUD.Mod` both run
  patching/init logic) and produces duplicate Multiplayer sync registrations
  (self-tend, food policy, assignment, area, apparel). `Sync.RegisterSyncMethod`
  returns the existing handler on a duplicate call, so these log lines alone
  don't prove any control actually fails — but broader duplicate side effects
  from double initialization are plausible and unverified. Worth a targeted
  compatibility fix (a reversible local bridge, not editing the Workshop DLL);
  none has been written yet.
- `Notify_NewLink was called but the link is already here` is a recurring,
  apparently benign log line during loads/reloads.
  Multiplayer Compatibility's VEF Advanced Resource Processor Harmony patch
  (closure/`__instance` mismatch) and Research Reinvented's `RR_Analyse`
  job/toil both log errors independent of any Multiplayer desync — don't
  assume a causal link to a desync or performance investigation without
  evidence.
- Several Workshop mods carry their own informal Multiplayer-awareness. For
  example, RaidAnimalFix (package under Steam Workshop ID `3797749592`) ships
  a `DesyncMonitor` that polls for `Multiplayer.session.desynced` via
  reflection and, client-side only, automatically calls our own
  `Multiplayer.Client.Rejoiner.DoRejoin()` ~2 seconds after detecting a
  desync (capped at 5 attempts per 10 minutes), plus a one-time (not periodic)
  large per-pawn job/pathing dump on desync or rejoin. This is informational,
  not a bug — it drives the same rejoin path the manual "Rejoin" button uses —
  but it means a desync can resolve itself before you notice unless you check
  logs or the `MpDesyncs` folder count. Expect other Workshop mods may do
  similar things; check before assuming an automatic rejoin was a manual
  action.
