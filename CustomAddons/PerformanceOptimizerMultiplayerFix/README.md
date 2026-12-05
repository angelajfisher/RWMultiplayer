# Performance Optimizer Multiplayer Compatibility 0.2.0

This is a narrow standalone compatibility addon. Load it after Multiplayer and before Multiplayer Compatibility on every peer. It repairs the ambiguous autosave lookup in Multiplayer Compatibility before that mod initializes, allowing its existing cache-separation and save/load hooks to install. It does not remove the independent MenuMultiplayerFix safeguards.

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
the backup. The existing MenuMultiplayerFix safeguards remain enabled.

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

Existing MenuMultiplayerFix 1.5.9 optimizer bypasses remain necessary. This addon
is not a replacement for those protections and removes none of them. Its role
throttle guard intentionally does not assert a general solution to multiplayer
cache determinism.

## Existing menu fix review

The installed main MenuMultiplayerFix 1.5.9 DLL has newer source than the
workspace's TV-only project. Its optimizer work is event-driven or Harmony-hooked;
startup reflection and IL rewrites are not per tick. Conduit compatibility uses
precomputed definition relationships; portrait RNG isolation is per relevant
portrait call. Some reflection remains in infrequent UI/command paths. No evidence
from current captures establishes those as TPS bottlenecks; changing binaries or
removing PO guards without the current original source and interaction tests would
risk regressions. The TV extension was not changed. No Workshop content was copied.
