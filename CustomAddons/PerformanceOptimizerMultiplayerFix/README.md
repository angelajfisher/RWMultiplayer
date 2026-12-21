# Performance Optimizer Multiplayer Compatibility 0.4.2

## Version 0.4.2: the PoShadow log is self-contained

The `PoShadow-*.log` now also carries the `Player.log` lines relevant to this analysis, as `PLAYERLOG
INFO/WARN/ERROR` lines (errors include the top four stack frames), so one file per machine is enough and
nothing is lost when `Player.log` rotates on the next restart. Mirrored: lines containing `[PO Shadow]`,
`[PO Multiplayer Compatibility]`, `PerformanceOptimizer` / `Performance Optimizer` (including Performance
Optimizer's own errors), `[Join point timing]` (when each host reload/cache clear happened),
`Rendering resumed after` (the minimized-window timing confound), Multiplayer Compatibility's
`interface cache` warning, and Multiplayer's desync-time messages. The mirror is installed at the very start
of this mod's constructor and backfilled from the game's in-memory message queue (last 1000 messages), so the
optimizer's own startup lines are included. At most 600 lines are mirrored. The file also starts with a
`HEADER` line (addon version, game version, `role=host|client`, local time), and each `BASELINE` line states
the role, so a host log and a joiner log can be compared directly.

## Version 0.4.1: shadow-verify and cost diagnostics are always on

0.4.0 made the diagnostics below opt-in through a `PoShadow.enabled` marker file. 0.4.1 removes the
marker: they are installed on every machine running this addon. They only act during a multiplayer
simulation; the log file is created lazily on the first multiplayer data (so single-player and menu sessions
write nothing), and only the newest 20 `PoShadow-*.log` files in `MpLogs` are kept. A `Player.log` line
`[PO Shadow] Diagnostics installed` confirms the install. There is no setting to switch them off; if a
diagnostic component fails to install it rolls itself back and logs `[PO Shadow] ... unavailable`.
Everything else in the 0.4.0 notes below still applies.

## Version 0.4.0: shadow-verify and cost diagnostics (`ShadowVerify.cs`)

Before reimplementing any Performance Optimizer (PO) cache deterministically, this measures whether it is
worth doing and whether PO's current cache ever returns a wrong value. It is local to each machine (nothing
is sent over the network). Output goes to `MpLogs/PoShadow-<timestamp>.log`
(`~/Library/Application Support/RimWorld/MpLogs/`; one summary block every 30 s of real time, plus at most
300 `MISMATCH` detail lines and a 16 MB cap).

What it records, and how it stays free of simulation side effects:

* `ForbidUtility.IsForbidden(Thing, Pawn)` and `Frame.WorkToBuild` (both PO caches stay enabled): on a PO
  cache **hit** the true value is recomputed and compared. PO's own hooks are bypassed for that one recompute,
  RNG state is saved and restored around it, and sampling depends only on tick and entity ids (never on
  timing or per-peer call counts). Pawns with a `HostFaction` are skipped for `IsForbidden` because that path
  can lazily rebuild regions. A mismatch line carries tick, map, pawn/thing ids, both values, and PO's
  `refreshTick`.
* Hostility response (`TryGiveJob`) and `Plant.TickLong`: timing and counters only, never re-executed
  (re-running `TryGiveJob` would consume job ids and RNG). In multiplayer the existing bypasses make both run
  on every call, so the measured cost is what an optimization could remove. Hostility is split by response
  mode and by whether a job came back; plants by whether PO would throttle them.
* A baseline of simulation time per tick (`TickPatch.DoTick`) so each cost is reported as a share of tick time.

Limits: it measures one machine's session, not host/joiner agreement; run it on both peers to compare. It is
validated only by a successful build and code review; it has not been exercised in a live game yet.


Version 0.3.1 bypasses Performance Optimizer's `SkillRecord.LearnRateFactor`
cache while multiplayer is active. Its pawn-only cache key omits the skill,
passion, direct-learning flag and changing learning saturation; using an entry
from another call can change skill XP and potentially shared simulation state.
The original game and other mod calculations run normally. The optimizer's
single-player cache remains enabled. Both peers must update and fully restart.
This addresses a confirmed cache-key flaw, not a proven cause of desync #45 or
#46. Release build succeeded; live multiplayer validation is pending.

Home for structural fixes between multiplayer and third-party performance mods or caches (no upstream
update would resolve them), plus opt-in optimizations with synchronized settings. Everything that
patches Performance Optimizer's hooks lives here, with one exception: the role-recache throttle, the
raid and floating-movement settings and the reload cache below were written for this addon, and the
cache bypasses below moved here from Desynctegrator.

## Version 0.3.0: Performance Optimizer cache bypasses moved here from Desynctegrator

Desynctegrator's five Performance Optimizer bypasses now live in this addon, with the same behavior:
`SunlightCachePatch`, `MoodCachePatch`, `MentalThresholdCachePatch`, `PlantSocialCachePatch` (plant
long-tick throttle and social-mode cache) and `HostilityCachePatch`. Each patches the optimizer's own
hook (found with `AccessTools.TypeByName`, a no-op when Performance Optimizer is not installed) so
that in multiplayer the optimizer's unsaved or per-machine caches cannot give different peers
different results; single-player keeps every optimization. They are installed after load, each in its
own Harmony instance (`angelajfisher.performanceoptimizer.<name>`) that rolls back on failure, and
their log lines are now prefixed `[PO Multiplayer Compatibility]`. Some bypasses cost performance.
Each one was previously confirmed to prevent the desyncs it targets; since the code is unchanged,
that still needs only a smoke check, not a new investigation: after updating, confirm the six
"... bypass" log lines appear.

**Update both addons together.** With Desynctegrator's old 1.7 build and this one both installed, the
same hooks would be patched twice. Desynctegrator's retained 1.6 binaries still contain the old
bypasses and this addon is not used on 1.6.

This is a narrow standalone compatibility addon. Load it after Multiplayer and before Multiplayer Compatibility on every peer. It repairs the ambiguous autosave lookup in Multiplayer Compatibility before that mod initializes, allowing its existing cache-separation and save/load hooks to install. It does not touch Desynctegrator's remaining fixes.

The repair and role guards pass 15 isolated checks against the installed optimizer and compatibility assemblies under both ARM64 and Rosetta. A live game test is still required.

This addon prevents Performance
Optimizer's single- and multi-holder ideology role `RecacheActivity` throttles
from suppressing per-faction role refreshes in multifaction multiplayer. It
checks the actual optional optimizer hook signatures and rebuilds their Harmony
callers after patching to account for Mono inlining. Ordinary single-player and
single-faction sessions retain optimizer throttling. Both participants must use
identical builds and fully restart. The 0.2.0 optimization additions require live multiplayer validation.

## RimWorld 1.7 invisibility cache safety

RimWorld 1.7 can query pawn invisibility from concurrent pathfinding jobs. The
older Performance Optimizer invisibility cache uses a non-thread-safe dictionary,
which can become corrupted and trigger repeated game errors. This addon removes
that cache's prefix and postfix on 1.7 when it detects the unsafe implementation.
Other optimizer caches remain enabled. The check runs at startup and when a game
loads or starts; restart after changing optimizer settings. Both multiplayer peers
should use the same addon build.

## Endless Horizon reload cache

Multiplayer's join-point save/reload creates new `Map` objects, which made the
Workshop mod Endless Horizon regenerate its map-edge rings (250ms-1s per map)
on every join point. `EndlessHorizonReloadCache.cs` carries that cache across
the reload.

## Raid and floating movement optimizations

Both changes apply only in multiplayer and default on for existing saves. Their
independent controls are in Mod Settings → Multiplayer Performance Compatibility
after loading the game. Settings are stored with the game and changes are sent
as synchronized multiplayer commands; all peers must use the same version.

* Assaulting non-player pawns in the ordinary Wait job check for an automatic
  attack every 12 game ticks instead of 4. Job-start and stance checks, combat
  wait jobs, player factions, and other duties retain the original behavior.
  An automatic attack can be delayed by up to 8 additional game ticks.
* When VEF calculates floating-animal movement, a matching speed from the same
  nested cell-cost call can be reused. There is no cross-tick or cross-call cache.
  A changed position/map, different pawn or direction, UI query, disabled setting,
  unrecognized movement patch, changed IL, or excessive nesting causes a fallback
  to the original calculation or disables the optimization. The reused call will
  not repeat stat evaluation or any side effects in that second evaluation.

The implementation is a candidate for live multiplayer testing. Back up the save
before a comparison, restart both peers with the same mod and settings, check the
log for installation failures, and compare one change at a time. If a desync or
odd combat/movement occurs, disable the relevant shared control and restart from
the backup. The cache bypasses above remain enabled.

The current regression fixture passes 51 checks on each of ARM64 and Rosetta,
including the actual game wait action, the installed VEF and doormat method
patches, nested and disabled movement scopes, guard failures, and game-component
save/load. It does not prove live multiplayer synchronization or measure TPS.
If either peer logs that an optimization could not install, disable that shared
option on all players before simulating: a different patch set on one peer can
otherwise produce different results.

## Why

The installed Performance Optimizer caches the last role refresh tick in a
static dictionary keyed only by the shared precept object. Its 30-tick throttle
allows the first faction's call and skips the second call. The separate ideology
faction addon deliberately refreshes the same precept once per relevant faction.
Therefore the optimizer key is missing faction identity and the warm-cache path
can suppress another colony's role state update. Both single- and multi-holder
variants use this pattern. Bypassing this throttle only in multifaction preserves
all underlying game/other mod role logic, at the cost of this one throttle.

The smoke fixture invokes actual installed Performance Optimizer Prefix methods
and actual Harmony-wrapped game role refresh targets using a controlled body:
9 checks pass separately under game Mono ARM64 and x86-64/Rosetta. It reproduces
single precept warm-cache suppression; checks both guarded prefix registrations,
multifaction bypass, single-faction throttle and re-entry into multifaction. A separate integration runs the existing 43 ideology-addon checks with the actual
Performance Optimizer single-role prefix and this guard installed, on both Mono
architectures. The fake ability used in the ability-list test is cleared before
saving because it has no game DefDatabase or Unity verb. These fixtures do not
simulate live join/catch-up, multiplayer networking or interactions with every
other Harmony patch.

## Why this is not a universal cache fix

The installed optimizer contains many unrelated caches and throttles: mood,
mental-break thresholds, sun glow, social mode, plant aging, job forbiddenness,
quest lodging, rendering and more. Some return cached results, some skip original
work, and some rewrite tick increments. Keys, invalidation, clocks and side effects
vary. An arbitrary asynchronous host cache snapshot cannot safely service a
synchronous client simulation query: it may arrive after the decision, omit an
entry, use a different map/faction context, or carry a stale value. Syncing all
entries also does not fix UI or other mods mutating simulation-visible caches.

A meaningful replacement must treat each cache separately: classify simulation
and UI use; define complete keys including faction/map and all mutable inputs;
make cache lifetime and invalidation deterministic across same-tick state changes;
restore cache state before any join/catch-up simulation; preserve original side
effects and random draws; and validate actual mod interactions and identical
host/client state over joins, saves, multiple maps, factions and game speeds.
Host synchronization is only viable with explicit tick-boundary ordering,
versioning and join snapshots, and is not automatically faster after bandwidth,
serialization and stalls. Pure derived caches with complete deterministic keys
may avoid networking entirely. Run live correctness tests and profiling before
re-enabling a specific optimization.

The cache bypasses in this addon (see 0.3.0) remain necessary and are not a general solution to
multiplayer cache determinism; the role throttle guard likewise intentionally does not assert one.

## Review notes

The bypasses' optimizer work is event-driven or Harmony-hooked; startup reflection and IL rewrites
are not per tick. No evidence from current captures establishes them as TPS bottlenecks; removing PO
guards without interaction tests would risk regressions. No Workshop content was copied or edited.
