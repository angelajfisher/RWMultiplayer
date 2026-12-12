# Custom Addons

Small mods built to make this specific multifaction campaign play correctly
in multiplayer: fixing vanilla or Workshop-mod assumptions that break once
two players each have their own faction, maps, ideology, and story settings,
or patching a third-party mod's own Multiplayer-compatibility layer where
it's gone stale. None of these are meant as general-purpose public releases.

Each addon has its own `README.md` with behavior, limitations, and
validation status — read that before changing anything. The agent-facing
overview in [`AGENTS.md`](../AGENTS.md) covers build commands and which
addon a new fix belongs in.

| Addon | Covers |
| --- | --- |
| [`QuestFactionFix/`](QuestFactionFix/README.md) | Per-faction quest ownership, letters, alerts, recruitment |
| [`IdeologyFactionFix/`](IdeologyFactionFix/README.md) | Per-faction ideology followers, roles, rituals, tree memories |
| [`PerformanceOptimizerMultiplayerFix/`](PerformanceOptimizerMultiplayerFix/README.md) | Structural third-party-compatibility fixes and opt-in performance settings |
| [`UpstreamCompatBridge/`](UpstreamCompatBridge/README.md) | Fixes for breakage expected to resolve once some other mod updates |
| [`GameplayNiceties/`](GameplayNiceties/README.md) | Small gameplay/notification-behavior fixes that aren't performance, desync-prevention, or faction-scoping of gameplay state |
| [`ThreatPauseVotes/`](ThreatPauseVotes/README.md) | Per-faction pause votes on automatic pauses |
| [`ColonyStorytellers/`](ColonyStorytellers/README.md) | Per-faction storyteller and difficulty |
| [`DryadHealingFix/`](DryadHealingFix/README.md) | Dryad healing-pod default |
| [`DesyncDiagnostics/`](DesyncDiagnostics/README.md) | Desync tracing and comparison tools |
| [`Desynctegrator/`](Desynctegrator/README.md) | Multiplayer compatibility fixes for campaign mods |
| [`UIRethemedCompat/`](UIRethemedCompat/README.md) | Multiplayer sync for the whole [LFS] UI Rethemed series (per-task work priorities, timed schedules, roles, shared priority settings, schedule undo) |
| [`PonpecoMegaMod/`](PonpecoMegaMod/README.md) | A curated local mod collection, not a Workshop copy |

If you're deciding where a new fix belongs: is it expected to resolve on its
own once some upstream mod updates? That goes in `UpstreamCompatBridge/`.
Is it a permanent structural mismatch with no update to wait for? Then it
depends on *what kind* of mismatch: a cache that can't survive Multiplayer's
save-reload cycle, a concurrency assumption that doesn't hold on CoreCLR, or
anything actually performance-related goes in
`PerformanceOptimizerMultiplayerFix/`. A gameplay-behavior or notification
quirk with no RNG/shared-state divergence risk (e.g. a vanilla job-giver
that doesn't path to wall-mounted furniture) goes in `GameplayNiceties/`
instead — don't stretch `PerformanceOptimizerMultiplayerFix/`'s scope to
cover it just because it's also "structural." If something doesn't fit any
of these, that's a sign a new addon is warranted, same as `GameplayNiceties/`
itself was.
