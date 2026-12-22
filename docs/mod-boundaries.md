# Mod boundaries and where a fix goes

The full rules. `AGENTS.md` ("Mod boundaries") keeps the hard rules and a one-line summary of the placement order.

- **Never modify a Workshop mod's own files** (DLL or XML under
  `steamapps/workshop/content/294100/`), even to fix a compatibility problem.
  Implement the fix as a Harmony patch and/or reflection shim living in one of
  our own custom mods instead.
- It's safe and encouraged to decompile an installed Workshop DLL (e.g. with `ilspycmd`, installed as a
  local `dotnet tool`) to understand its internals before writing a
  compatibility patch.
- **Choosing where a fix goes.** Ask these in order and stop at the first
  yes (this file is the only copy; `AGENTS.md` and `CustomAddons/README.md` point here). Look at *why* the bug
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
