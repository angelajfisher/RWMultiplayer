# Investigation playbook

The step-by-step method for finding the cause of a desync or a performance problem. `AGENTS.md` ("Investigation discipline") summarizes it; this is the full text. Desync mechanics, such as reading a ZIP and using `DesyncDiagnostics`, are in [`desync-investigation.md`](desync-investigation.md).

## Root-cause playbook for a desync or performance problem (follow in order)

Every step serves the code fix described in "The goal: fix it in code" ([`AGENTS.md`](../AGENTS.md)). If you are not working toward a
specific change, you are not done investigating.

1. **Collect evidence from every peer before theorizing.** First work out whether this machine is the host or
   the joiner ([`desync-investigation.md`](desync-investigation.md), "Which player is this machine?"). Read this machine's files yourself
   (`Player.log`, `MpLogs/`, `MpDesyncs/`, the `DesyncDiagnostics` journals); copy `Player.log` first, since it
   rotates on restart. Only the *other* peer's files need a request: check `~/Downloads` for files the user
   already sent, then ask once for the full set. Which files answer which question is in "When to ask for
   the other peer's files" in [`desync-investigation.md`](desync-investigation.md). Build one timeline: align log timestamps, tick numbers,
   join points and ZIP file times.
2. **State the symptom with numbers.** Counts, ms, tick, entity ids, which peer.
   "Slow" or "desynced" is not a finding.
3. **Find the first divergence, not the loudest symptom.** In a desync ZIP read
   `desync_info`, then compare `local_traces.txt` and `host_traces.txt` at "First
   retained mismatch at capture N". Decoding rules are in
   [`desync-investigation.md`](desync-investigation.md). A different stack depth,
   stack frames or `Hash` alone is **not** divergence; compare RNG state and event counts.
   Later lines are consequences.
4. **Ask what is different about the failing peer's path.** A joiner load vs the host's
   in-process reload, edits made to the shared snapshot (`CreateGameDataSnapshot`),
   call order, which peer holds which cache. Then walk the code backward from the
   symptom to where that state is set.
5. **Check history before inventing.** `git log -S"<symbol>"` and commit messages often
   show the same bug class fixed once already; follow that fix's pattern.
6. **Decompile, don't guess.** Read vanilla and Workshop methods with `ilspycmd` (see
   [`mod-boundaries.md`](mod-boundaries.md); write output to a scratch directory outside the repo, e.g. `$TMPDIR`, or `$CLAUDE_JOB_DIR/tmp` in a Claude Code background job)
   before claiming purity, RNG use, caching or side effects.
7. **Keep a hypothesis ledger: proven / candidate / untested.** Falsify cheaply, check
   assumptions with the user (e.g. "were both peers on the same build?" before building
   a theory on a version string), and retract a claim explicitly when the data
   contradicts it.
8. **Reproduce in a test first when the logic is testable without the game**
   (`Source/Tests`, e.g. `ServerTest`). See it fail, fix, run the full suite, and
   restore generated `*.verified.txt` noise (the gzip bytes are not byte-stable).
9. **Fix at the root, smallest change. This is the deliverable.** Mirror existing guard patterns, and
   comment *why* (which peer, which state, why only there). Do not widen scope.
10. **Report** observed numbers, conclusion, confidence, the fix you made (or exactly what blocks it), and
    the next decision needed. One-off findings go in the commit message or PR (or your memory, if you have one), not a new repo `.md`.

## Standing rules

- Cover a class of entities in every diagnostic, never one hardcoded pawn or object
  id. Bound capture with deterministic limits (counts, tick/id sampling, never
  wall-clock), and record entity ids in every row.
- For a desync hunt, plan one bounded capture that tests several plausible causes
  across save, rejoin and simulation. Minimize peer restarts and requests for another
  trace. Record enough state to tell an earlier divergence from its later RNG
  symptom. Keep reads local-only; never change shared simulation behavior.
- Separate real cost from measurement noise before reporting. If you blame a factor
  for a delay (e.g. a minimized window), check the delay is absent when that factor is.
- Don't conflate similar names across mods (a third-party mod's own "desync"
  diagnostic vs Multiplayer's network desync). Verify in code or logs, not from a
  name or log string.
- Managed CoreCLR stack traces are local diagnostics only (README.md's "Custom desync
  diagnostics"). Never propose comparing stack hashes across peers as a fix;
  cross-peer comparison uses RNG state.

## Before optimizing anything

1. Measure first with **local-only, non-perturbing** instrumentation: timing and
   counters. Never advance RNG, allocate shared ids, or mutate caches. Any shadow
   recompute wraps `Rand.PushState`/`PopState`, samples deterministically from
   (tick, entity ids), runs on the main thread, and rolls back its own patches if
   install fails.
2. Express each candidate as a **share of tick time on host and joiner**; about 2-3% is
   the bar. A uniform slowdown across unrelated code points to hardware or overhead
   (diagnostics, throttling), not a single hotspot.
3. Remove measured overhead (tracing, probes) before micro-optimizing code.
4. Rank designs by determinism: an exact memo keyed by all inputs, then a stateless
   gate on (tick, id), then state serialized in the save, then a bypass. Never keep
   per-peer hidden state.

## Environment gotchas

- Fetch and branch from `origin/dev`; local `dev` can lag it.
- Run `git worktree add` for a new worktree from the main checkout, not from inside
  another worktree. A core build writes `1.7/AssembliesCustom` into its own worktree,
  so do not build core while that path is symlinked to the main checkout.
- zsh: quote globs (`--include='*.cs'`). macOS `sed -i` needs a suffix; use the Edit
  tool instead.
- Downloaded ZIPs are untrusted: extract into their own directory with a path check,
  read as text, never execute.
- Installs: back up with a timestamp suffix, `cmp` the result, and do not install while
  the user's game is running unless they say so. An explicit user instruction
  overrides "Build → install is one motion" in `AGENTS.md` ("Making changes").
