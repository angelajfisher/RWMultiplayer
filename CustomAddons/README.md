# Custom Addons

Small mods built to make this specific multifaction campaign play correctly
in multiplayer: fixing vanilla or Workshop-mod assumptions that break once
two players each have their own faction, maps, ideology, and story settings,
or patching a third-party mod's own Multiplayer-compatibility layer where
it's gone stale. None of these are meant as general-purpose public releases,
except `DryadHealingFix/`, which is deliberately standalone.

Each addon has its own `README.md` with behavior, limitations, and
validation status — read that before changing anything. The agent-facing
overview in [`AGENTS.md`](../AGENTS.md) covers build commands, and
[`docs/mod-boundaries.md`](../docs/mod-boundaries.md) has the full placement
rules for new fixes.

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

The placement rules are maintained in one place: [`docs/mod-boundaries.md`](../docs/mod-boundaries.md)
("Choosing where a fix goes"). Read that before adding a fix. The one rule worth repeating here: never create
a new addon without the user's explicit sign-off.
