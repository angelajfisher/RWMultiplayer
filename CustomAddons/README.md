# Custom Addons

Small mods built to make this specific multifaction campaign play correctly
in multiplayer: fixing vanilla or Workshop-mod assumptions that break once
two players each have their own faction, maps, ideology, and story settings,
or patching a third-party mod's own Multiplayer-compatibility layer where
it's gone stale. None of these are meant as general-purpose public releases,
except `DryadHealingFix/`, which is deliberately standalone.

Each addon has its own `README.md` with behavior, limitations, and
validation status — read that before changing anything. The agent-facing
overview in [`AGENTS.md`](../AGENTS.md) covers build commands and the full
placement rules for new fixes.

| Addon | Covers |
| --- | --- |
| [`MultifactionCompat/`](MultifactionCompat/README.md) | Anything that breaks only because there are several player factions: per-faction quest ownership, letters, recruitment, alerts and popups (vanilla or third-party, including display-only ones); multiplayer sync for the whole [LFS] UI Rethemed series |
| [`IdeologyFactionFix/`](IdeologyFactionFix/README.md) | Per-faction ideology followers, roles, rituals, tree memories |
| [`PerformanceOptimizerMultiplayerFix/`](PerformanceOptimizerMultiplayerFix/README.md) | Everything that patches Performance Optimizer's own caches/hooks, other structural cache/threading fixes, and opt-in performance settings |
| [`UpstreamCompatBridge/`](UpstreamCompatBridge/README.md) | Fixes for breakage expected to resolve once some other mod updates (all Romance on the Rim fixes live here) |
| [`GameplayNiceties/`](GameplayNiceties/README.md) | Small gameplay/notification quirks that would exist with a single player faction too, with no RNG/shared-state risk |
| [`ThreatPauseVotes/`](ThreatPauseVotes/README.md) | Per-faction pause votes on automatic pauses |
| [`ColonyStorytellers/`](ColonyStorytellers/README.md) | Per-faction storyteller and difficulty |
| [`DryadHealingFix/`](DryadHealingFix/README.md) | Dryad healing-pod default. **Standalone by design**: no Multiplayer or faction dependency, so it also works outside this campaign |
| [`DesyncDiagnostics/`](DesyncDiagnostics/README.md) | Desync tracing and comparison tools |
| [`Desynctegrator/`](Desynctegrator/README.md) | Desync fixes for specific campaign mods that are not Performance Optimizer, not upstream-fixable and not about faction ownership |

`PonpecoMegaMod/` is a gitignored local mod collection (not a Workshop copy) and is not part of the
repository.

## Where does a new fix go?

Ask in this order and stop at the first yes:

1. **Does it only break because there is more than one player faction?** (something iterates every
   map, pawn, quest, letter or alert without asking whose it is) → `MultifactionCompat/`, even if it
   is display-only. Ideology-specific per-faction state → `IdeologyFactionFix/`. A vanilla alert that
   is not tied to quests goes in the core fork (`Source/Client/Alerts/`) instead.
2. **Does it patch Performance Optimizer's own caches or hooks, or fix a structural cache/threading
   mismatch (identity-keyed caches vs. the save/reload join point, CoreCLR concurrency), or is it a
   performance option?** → `PerformanceOptimizerMultiplayerFix/`.
3. **Is it a bug between two mods that an update from either side would resolve?** →
   `UpstreamCompatBridge/`, with a `RequiresUpstreamFix` flag wired into its removal notice. All
   Romance on the Rim fixes go here.
4. **Is it a desync (shared ID, RNG, per-peer state) caused by one specific campaign mod, with none of
   the above applying?** → `Desynctegrator/`.
5. **Would it also exist with a single player faction, and carry no RNG/shared-state risk?** →
   `GameplayNiceties/`.
6. Otherwise a new addon *may* be warranted, but only with the user's explicit sign-off. New addons
   are a last resort (each is another mod every player must install and keep in sync): re-check steps
   1-5 first, then propose it and wait for approval. Don't force the fix into the nearest-sounding
   name either.
