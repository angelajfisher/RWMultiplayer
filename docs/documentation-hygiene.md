# Documentation and file hygiene

The full rules. `AGENTS.md` ("Documentation and file hygiene") keeps the short version.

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
  a recurring gotcha) → `AGENTS.md` or `docs/`.
- A one-off investigation's findings (a specific capture, a specific
  timestamped log analysis, numbers from one session) → report it in the
  conversation or save it to your memory if you have one and it is durable; **do not** write it to a new
  `.md` file in the repo. If the user explicitly asks for a persisted investigation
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
2. `CustomAddons/README.md` (the addon table) and `AGENTS.md`'s addon table. The
   placement rules exist only in [`mod-boundaries.md`](mod-boundaries.md).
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
