# Local health and frame capture

Install the same Multiplayer build on every peer and restart. With the game
unpaused, press Ctrl+Shift+F8 (Fn too if needed). The capture stops after 15
seconds, or when the same hotkey is pressed again. Reports are saved locally to
`~/Library/Application Support/RimWorld/MpLogs/RenderProfile-*.txt`.

Keep camera, game speed and tracing settings stable during each capture. Record
on the affected player; for a meaningful comparison use the same save and camera
and change one variable at a time. State whether any threat forced normal speed.

This build keeps a small set of frame stages, the overall simulation update,
per-map tick totals, map pre/post tick, tick lists, pathfinder job completion,
storyteller, world/constant ticker, and health-interval and immunity stages. It removes the old
full path-follower sweep, job-attribution table, mod-component scan and per-pawn
render hooks. Each hediff group records inclusive time by definition, runtime
type and selected method for base hediff interval ticks, injury interval ticks,
and hediff-with-components post-interval ticks. Groups are capped at 256 and
excess calls are reported. Groups can overlap when an override calls its base;
mod overrides not calling those methods, other health work, and worker-thread
work can be missed. The capture itself adds overhead, particularly for frequent
hediff calls. No pawn names are recorded.

The map table shows achieved ticks per second, measured elapsed time, desired
speed and the effective multiplier at start and end. Speeds are not sampled
continuously. Map-tick time and stage time include waits, and nested timings
are not additive. Frame timings are main-thread elapsed measurements, not GPU
measurements. Coverage notes identify missing/failed hooks. The full capture is
local and off until triggered; hooks return before reading timers while disabled.
During multiplayer, the report also summarizes the gap between the server's
available clock steps and the client's processed steps, with start/end, range,
time-weighted mean and estimated time at 7, 40 and above 90 steps. This is
sampled once per rendered frame and assumes the value held between samples;
long frames and late packets can hide changes. A small buffer is normal, the
gap is not measured in map ticks or milliseconds, and server-side decisions
also depend on other players and server estimates.
The report also summarizes the latest server-reported base pacing interval in
milliseconds per multiplayer clock step. It is sampled once per frame and is
not map TPS or the actual elapsed time between server steps: extra server
slowdown, freezes, and client-side pacing adjustments are not included.
Map-stage measurements aggregate all maps and tick-list kinds. They are
inclusive elapsed times, not CPU time: pathfinder completion can include waits
for worker jobs. Tick-list timings include health work and are not additive.
World tick timings are broken down into world pawns, objects, components,
factions and ideology; pawn tick and interval timings, jobs, movement, needs,
health, mind state, interactions and equipment help distinguish pawn work from
other tick-list work. These timings include child calls and waits, aggregate
across maps, and do not attribute all modded overrides. Pawn hooks are frequent
and add capture overhead, so compare with profiler disabled too. While inactive,
the hooks return before reading clocks, but their dispatch still has some cost.
Movement timing also includes nested cell-entry, next-cell setup, both movement
cost overloads and pawn speed calculations. These stages overlap and include
other mods' patches; compare the same workload after the ideology update.
Ideology manager time is also broken down into ideology ticks, role ticks,
single/multi role refreshes and, when loaded, the faction fix's believer count.
Nested scopes and recursive role refreshes overlap; they must not be added.
The two ideology count/obligation getters and the global alive-pawn list getter
are measured separately to locate repeated follower scans and list rebuilding.
The report also records up to 512 UI-context changes at the UI root, resource
readout, gizmo grid, and low-food alert. The first three are sampled on Unity
repaint events, when the UI is drawn. Each includes current and local faction,
map ownership, resource-counter and designation-manager ownership, selected
building/faction, and aggregate resource counts. Low-food sampling covers up to
32 maps and shows the overall alert result, not its specific source map. Raw
edible-unit totals are not nutrition; process-local counter IDs cannot be compared
across computers. Samples are local, read-only, and taken only during capture;
unchanged repeated states are omitted and dropped changes are counted.
When the faction ideology index is present, the capture also times index
rebuilds, mutation entries, component ticks, uncached fallback scans, and its
known pawn/map/caravan/transport mutation methods. Event-method calls are not
the same as successful invalidations: they include loading, UI calls, nested
events and pawns outside player factions. Rebuild and uncached timings overlap
the pawn-list getter, so do not add them together. These hooks report frequency
and cost but do not link an individual event to a particular rebuild.
It cannot by itself distinguish GPU saturation from main-thread stalls. During
a capture, pause latency records the interval from the local pause vote to its
execution in the local simulation. This does not include input processing before
the vote or independently measure when the server processed it. To measure it,
start a capture, request a pause and let the capture finish.

The headless regression fixture validates hook registration, grouping, caps,
exceptions, disabled behavior and hotkey registration on ARM64 and x86-64 game
Mono. It runs on a throwaway copy of the game assembly with selected Unity-only
initializers disabled; it does not modify the installed game. Live Unity input,
rendering, multiplayer sync and health behavior still require in-game testing.
In one isolated run of 200,000 stubbed hediff calls, ARM64 took 1.2 ms without
the health hook and 13.2 ms with it disabled; Rosetta took 1.8 ms and 21.8 ms.
These microbenchmarks measure hook overhead only, not game FPS or full tick cost.
