# Optimizer assessment: plant long ticks

The 2026-11-27 joiner capture used x86-64/Rosetta, 2940x1846, 172
viewed-map pawns and Superfast throughout. It recorded 30.8 TPS, 5.1
frames/second, and 194.66 ms mean frame time. Server desync tracing was
enabled and local tracing mode was Fast. This capture predates the 0.1.1
initialization repair and is not a controlled measurement of that repair.
Instrumented map-tick elapsed times were 13.706 ms/tick and 2.807 ms/tick
for maps 1 and 6. They include waits and overlap other reported stages.
The report does not attribute map-tick cost to plants or any specific mod.

For an actionable baseline, both peers should use identical builds, have the
0.1.1 addon before Multiplayer Compatibility, and turn off the host's Desync
traces setting. Record both peers concurrently at 3x with a fixed camera and
resolution for 15 seconds, then record 1x with the same conditions. Report
the actual trace flag, architecture, frame timing, each map's TPS and map-tick
cost. Don't compare architectures or cache safeguards in the same run as a
change to tracing, speed, view, save, or mod list. Disabling traces means losing
detailed stack evidence for any desync during the capture.

## Plant throttle

The installed optimizer's `Optimization_Plant_TickLong` stores the last run
tick in a static, non-saved dictionary keyed by thing ID, and defaults to a
6000-tick interval. For throttled plants it may skip the normal plant tick,
while separately running component long ticks, and replaces vanilla 2000-tick
increments with the configured refresh rate. Multiplayer Compatibility's
simulation/interface cache separation does not establish the same prior cache
history on a joining peer and a running peer.

The actual installed optimizer prefix was exercised using a controlled pawn-free
game fixture: an existing peer with a cached execution at tick 0 skipped at tick
2000, while a fresh cache at the same tick ran the tick with a 6000 increment.
This reproduces a divergent decision, not an end-to-end desync or a real-save
performance measurement. The complete fixture passed 19 checks on ARM64 and
19 on Rosetta. Keep the MenuMultiplayerFix plant bypass until there is a
deterministic replacement and a controlled live comparison.

The test's phase values and cache eviction are controlled inputs; it does not
prove the exact observed game desync was this issue. No menu patch or runtime
setting is changed by the test.

## 2026-11-28 raid captures

Both players ran ARM64 with server tracing off, after the 0.1.1 repair. The
host log confirms optimizer compatibility initialized. Both pairs report
Superfast because the profiler records the desired speed rather than the
effective raid-imposed speed. The user confirmed the first pair was slowed
to 1x by the raid; the second pair ran faster. The two capture pairs occurred
at different times during an evolving fight, so their timings are not a
controlled before/after benchmark.

First pair: host/joiner map-1 TPS 18.50/18.11 and map-1 tick elapsed
13.166/14.625 ms per tick. Second pair: 39.89/37.99 TPS and
9.775/10.647 ms per tick. Map 6 measured 1.572/2.000 and 0.939/0.992
ms per tick respectively. Both players were viewing map 1, with approximately
130 pawns; elapsed tick timings include waits and profiler overhead.
The profiler's TickManagerUpdate scope also includes other work and waits and
cannot identify a responsible mod or isolate the plant optimization. The
next step is narrower, comparable tick-stage profiling on the heavy map before
changing any safeguard.

## 2026-11-28 detailed raid captures

At effective 1x, both machines attributed roughly 1.7–1.8 seconds of each
15-second capture to `JobTrackerTickInterval`; pawn interval totals include
that time and must not be added to it. At effective 6x, the leading measured
child stage was `PatherTick` at approximately 2.3 seconds per capture on each
machine. The raid workload changed, so compare these as observations rather
than a controlled speed experiment. Plant `TickLong` was only 15–20 ms over
each capture. The profiler reports no skipped stages, so disabling the plant
safeguard has little measured upside for this raid and a known rejoin risk.
These elapsed times include profiler overhead, waits and other mods' patches.

## 2026-11-28 detailed job and path captures

In the 1x pair, the job driver's interval function accounted for 1082/1363 ms
over 15 seconds (host/joiner), inside the larger job-interval total. Constant
think-tree lookup accounted for 204/236 ms. In the faster pair, the driver
interval cost fell to 82/85 ms, while path following consumed 2476/2510 ms
inclusive. Instrumented collision, movement-percent and path-refresh checks
accounted for only a small part of path-following time; these timings cannot
identify the uninstrumented child, Harmony patches, waits, or instrumentation
effects. The two captures occurred at different stages of an evolving raid.

The 11:52 saved snapshot of map 1 contains 131 pawns with a current job: 77
with JobDriver_Wait and 35 with JobDriver_Goto. This is a save-time snapshot,
not a breakdown of time consumed by those jobs during the later captures. The
wait driver's interval can invoke auto-attack behavior; the path follower can
enter cells, handle doors, request paths, and update position. Do not infer a
specific expensive operation from aggregate timings. Further work should
attribute job actions by job/driver and subdivide path cell-entry/request work,
without dropping or throttling simulation operations.

## 2026-11-28 job attribution and full path captures

At 1x, the `Wait` job/`JobDriver_Wait`/last interval action group measured
1126 ms on the host and 1274 ms on the joiner over 15 seconds, within driver
interval totals of approximately 1.1/1.3 seconds. Group elapsed time includes
the whole driver call and any Harmony patches, not just the labelled delegate.
The other job groups were much smaller. The earlier raid save contains 33 pawns
with the `Wait` job, all assigned `AssaultColony` and the same faction; this
strongly suggests raiders are involved, but the saved state is not itself a
timed attribution. Vanilla's wait interval can run auto-attack checks.

At effective 6x, path following measured 2336/2363 ms inclusive, of which
`TryEnterNextPathCell` covered 2143/2168 ms and its nested static
`CostToMoveIntoCell` covered 1038/1047 ms, host/joiner. Do not add these nested
times. Movement cost calls include stat lookup, path-grid calculation, terrain,
buildings and other game/mod patches. Their individual costs have not been
isolated. Both peers ran ARM, server tracing was disabled, and capture coverage
notes and job-attribution error/overflow counters were empty/zero. Per-call
instrumentation affects timings, and the 1x and 6x captures are not a
controlled same-state comparison.

## Candidate: floating-animal movement

The targeted 6x capture measured approximately 1120 ms in 2216 calls to
`Pawn.TicksPerMove`, across all callers, nested under several paths. The static
cell-cost method normally calls that speed calculation once. Vanilla Expanded
Framework's `DisablePathCostForFloatingCreatures` postfix calls it again for a
floating animal and may call it yet again for water-striding animals. Hovering
support is enabled in the host settings, and map 1's saved raid has 17 sky eels
whose definition includes VEF's floating component. Their exact contribution
was not measured; the global difference between call counts cannot establish
which calls or pawns are responsible.

`TicksPerMove` calls `GetStatValue(MoveSpeed)` without a stat-cache lifetime.
The VEF postfix and other Harmony patches execute around the vanilla movement
calculation, and there is no verified guarantee that other patches cannot
change state or rely on repeated evaluation between those calls. Reusing a
result, even just during a cell-cost call, needs a guarded compatibility design
and equivalence tests covering other patches, moving states, weather, health,
reentrancy, joins and deterministic multiplayer. Do not install a memoization
patch on the basis of the aggregate profile alone.
