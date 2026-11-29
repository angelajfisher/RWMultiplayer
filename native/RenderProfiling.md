# Local health and frame capture

Install the same Multiplayer build on every peer and restart. With the game
unpaused, press Ctrl+Shift+F8 (Fn too if needed). The capture stops after 15
seconds, or when the same hotkey is pressed again. Reports are saved locally to
`~/Library/Application Support/RimWorld/MpLogs/RenderProfile-*.txt`.

Keep camera, game speed and tracing settings stable during each capture. Record
on the affected player; for a meaningful comparison use the same save and camera
and change one variable at a time. State whether any threat forced normal speed.

This build keeps a small set of frame stages, the overall simulation update,
per-map tick totals, and health-interval and immunity stages. It removes the old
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
It cannot by itself distinguish GPU saturation from main-thread stalls or show
when an input was processed by the server.

The headless regression fixture validates hook registration, grouping, caps,
exceptions, disabled behavior and hotkey registration on ARM64 and x86-64 game
Mono. It runs on a throwaway copy of the game assembly with selected Unity-only
initializers disabled; it does not modify the installed game. Live Unity input,
rendering, multiplayer sync and health behavior still require in-game testing.
In one isolated run of 200,000 stubbed hediff calls, ARM64 took 1.2 ms without
the health hook and 13.2 ms with it disabled; Rosetta took 1.8 ms and 21.8 ms.
These microbenchmarks measure hook overhead only, not game FPS or full tick cost.
