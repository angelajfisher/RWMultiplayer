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
"Mod boundaries" has the full placement
rules for new fixes.

| Addon | Covers |
| --- | --- |
| [`MultifactionCompat/`](MultifactionCompat/README.md) | Anything that breaks only because there are several player factions: per-faction quest ownership, letters, alerts (vanilla or third-party, including display-only filtering of another colony's things), recruitment, **and all multiplayer fixes for the [LFS] UI Rethemed series** (Work, Schedule, Core, History, Quests, Relationships, Loading Screen; code in `Source/UIRethemed/`). UI Rethemed edits that go straight into saved state or per-machine settings are synced by the generic `StateSync` engine plus one `StateChannel` per piece of state; add new UI Rethemed fixes there, not as one-off patches elsewhere. Formerly `QuestFactionFix`; its saved types keep the legacy `MultiplayerQuestFactionFix` namespace (see `LegacySavedTypes.cs`) and must not be renamed |
| [`IdeologyFactionFix/`](IdeologyFactionFix/README.md) | Per-faction followers, roles, rituals, tree memories (also `FollowerIndex.md`) |
| [`PerformanceOptimizerMultiplayerFix/`](PerformanceOptimizerMultiplayerFix/README.md) | Everything that patches Performance Optimizer's own caches/hooks (sunlight, mood, mental-break, plant/social, hostility bypasses; role throttle guard), other structural cache/threading fixes (Endless Horizon reload cache, invisibility cache), and opt-in synchronized optimizations — no upstream fix to wait for |
| [`GameplayNiceties/`](GameplayNiceties/README.md) | Small gameplay/notification-behavior fixes with no RNG/shared-state divergence risk that would exist even with one player faction — not performance, desync-prevention, or anything about which faction owns or sees something (that is `MultifactionCompat/`) |
| [`ThreatPauseVotes/`](ThreatPauseVotes/README.md) | Per-faction pause votes on automatic pauses |
| [`ColonyStorytellers/`](ColonyStorytellers/README.md) | Per-faction storyteller and difficulty |
| [`DryadHealingFix/`](DryadHealingFix/README.md) | Dryad healing-pod default. **Standalone by design** — no Multiplayer/faction dependency; keep it separate |
| [`DesyncDiagnostics/`](DesyncDiagnostics/README.md) | Desync tracing and comparison tools; when and how to use, add and retire probes is in [`docs/desync-investigation.md`](../docs/desync-investigation.md) |
| [`Desynctegrator/`](Desynctegrator/README.md) | Desync fixes for specific campaign mods (What's Today's Menu, Fertile Fields, Nice Bill Tab, Vanilla Events Expanded, Visual Tweaks, Dubs Bad Hygiene, Shoo, Tech Advancing) that are not Performance Optimizer, not upstream-fixable and not about faction ownership. Retains 1.5.x 1.6 binaries (incl. the old PO bypasses and a TV extension) that are not rebuilt |
| [`UpstreamCompatBridge/`](UpstreamCompatBridge/README.md) | Bridge-category fixes expected to be resolved by an upstream mod update (includes but isn't limited to WVC/Gene Assistant-specific ones: also Animals Logic, RealDining, Open The Windows, Doormats, VEF). **All Romance on the Rim multiplayer fixes live here** (`Source/RotR/`) — add new ones there, not to Desynctegrator or Multifaction Compatibility |

`PonpecoMegaMod/` is the user's local mod collection and is **gitignored** (`CustomAddons/.gitignore`), so it is
absent from clones and worktrees. It is not a wholesale Workshop copy; check its actual contents before changing
anything near it.

## Where does a new fix go?

The placement rules are maintained in one place: [`AGENTS.md`](../AGENTS.md), under "Mod boundaries" →
"Choosing where a fix goes". Read that before adding a fix. The one rule worth repeating here: never create
a new addon without the user's explicit sign-off.
