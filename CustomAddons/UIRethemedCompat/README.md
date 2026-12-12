# UI Rethemed Multiplayer Compatibility

Multiplayer support for the [LFS] UI Rethemed mod series (Core, Work, Schedule,
History, Quests, Relationships, Loading Screen). Package id
`angelajfisher.uirethemedcompat`, RimWorld 1.7. **Every player must enable it.**

## Why it exists

Vanilla Multiplayer syncs the *vanilla* UI's calls (`SetPriority`,
`SetAssignment`, ...). The UI Rethemed mods add their own saved state and
per-machine settings and edit them with plain dictionary writes. The
simulation reads that state, so an edit that exists on only one machine makes
the two machines pick different jobs and desync. Seen in practice: a joiner set
"pruning" to priority 1 in the Work tab; the host's pawn sowed while the
joiner's pruned (first mismatch at the pawn's job choice, tick 27089345), and
the joiner's change was lost on the rejoin.

## How the sync works (`Source/Sync/`)

Not a patch per edit path — the Work mod alone has hundreds — but one engine
that watches the state itself. Per frame, before any tick runs:

1. diff each *channel* (a mod's state exposed as `key -> text`) against the last
   agreed value;
2. send every change as one synced Multiplayer command (`StateSync.ApplyState`)
   and put the old value back locally;
3. when the command executes, every peer writes the same value at the same tick
   and runs the follow-up the mod would have run (re-order work, end a
   now-forbidden job).

After the tick, whatever the simulation did becomes the new agreed value. The
simulation therefore never reads a value the other players lack. Edits appear
after the command round trip, like any vanilla Multiplayer UI action. Nothing
runs outside multiplayer, so single player is unchanged.

Adding a mod or a new piece of state = one `StateChannel` subclass (snapshot,
write, optional side effects). Nothing else changes.

## Per-mod review (reviewed 2026-12-12)

| Mod (version reviewed) | What it writes | Handling |
| --- | --- | --- |
| **Work** 1.10.0 | Per-task priorities (`TaskPriorities`), hourly schedules (`WorkSchedules`), roles and priority scale (`WorkRoles`), max/default/burning/interested priority (per-machine config read by the simulation) | Channels `work.tasks`, `work.hours`, `work.roles`, `work.settings`. Its UI-time `Tasks.Reorder` (ends the pawn's current job from UI code) is skipped and re-run on apply. `WorkRoles.LoadedGame` rescales every pawn on load using the local max, so shared settings are adopted before it runs. Normal numbered priorities already sync through `SetPriority`. |
| **Schedule** 1.5.0 | Only `Pawn_TimetableTracker.SetAssignment` and `AreaRestrictionInPawnCurrentMap`, both already synced by Multiplayer | Schedule data is safe. Fixed the mod's feedback: it checks "did the hour change?" right after a call that is only queued, so undo history, the confirm sound and template matching never saw the edit. `SchedulePatches` counts a queued edit as a change. |
| **Core** 1.40.1 | Allowed-area window and area picker use vanilla `Area.Invert/Delete`, `TryMakeNewAllowed` and the area setter | Already synced by Multiplayer; nothing to add. `TrendBook` only samples for graphs (observation-only). |
| **Quests** 1.3.1 | `Quest.Accept` (synced), `dismissed` and `hiddenInUI` | Dismiss/ownership live in `QuestFactionFix/` (`UiRethemedQuestsPatch`). `hiddenInUI` for finished quests is display-only. |
| **History** 1.3.0 | Harmony postfixes on `Thing.TakeDamage`, `Pawn.Kill`, `IncidentWorker.TryExecute`, `Kidnap` record combat/work history | Observation-only: no RNG use, no writes to simulation objects. Listed in `ComponentAudit`. |
| **Relationships** 1.1.1 | Display only | Nothing to sync. |
| **Loading Screen** 1.6.0 | Replaces how the loading window is drawn and slices post-load work across frames | No game state. Not reviewed for interaction with Multiplayer's join-point timing; if a join point stalls, check this first. |

None of the seven mods uses `Rand` outside the UI.

## Shared settings

`max/default/burning/interested priority` are per-machine config but the
simulation reads them (new colonists' starting priorities, schedule clamping,
the rescale on load). The host's values are saved into the game (`SharedSettings`
game component) and every player is forced onto them, including on rejoin. A
joiner's own config file is overwritten in memory with the shared values; a
change made in the settings window goes through the same sync (the slider
snaps back until the command arrives). A non-host that finds nothing saved
uses the mod's built-in defaults, never its own config.

Removing this addon from a save that already holds `SharedSettings` logs a
"could not find class" error on load (harmless, same as other addons' saved
components).

## Startup audit

`ComponentAudit` lists UI Rethemed's saved components at startup and warns
about any that is neither synced nor reviewed observation-only, so a future UI
Rethemed feature cannot quietly become another desync source. Bindings to the
Work mod are by name; if an update renames something, the log says which
member is missing and that the channel is off (an `Error`, not a silent skip).

## Limitations / known gaps

- Edits to synced state show up after the command round trip (flicker on drag).
- The sync uses the issuer's command order; two players editing the same
  pawn's same task at once resolves to whichever command runs last.
- It does not stop a player from editing another faction's pawn through the mod
  UI beyond what the mod's own pawn list already allows.
- The load-time rescale (`WorkRoles.LoadedGame`) only uses the shared max if
  Multiplayer already counts as connected when the joiner loads the snapshot.
  Unverified. If a joiner's own max differs from the host's and priorities look
  rescaled after joining, that is the cause; keep both configs equal as a
  precaution until it is confirmed.
- Per-pawn dictionaries are keyed by load id; a pawn that no longer exists when
  the command runs just skips the follow-up.

## Validation status

- Builds clean for 1.7 (`-p:RimWorldVersion=1.7`), 0 errors.
- Every reflected member name (22) verified against the decompiled
  Work 1.10.0 source.
- **Not yet verified in a live two-player session.** Needed: with this addon
  on both machines, set a per-task priority (e.g. pruning = 1) on the joiner,
  confirm the host sees it and no desync; same from the host; change max
  priority and confirm both settings windows agree; rejoin and confirm the
  shared settings come back. Look for `[UI Rethemed MP]` lines in `Player.log`
  (`syncing work.tasks edit for ...`).
- Schedule: the "edits don't stick" report was not reproduced from logs; the
  undo/feedback fix is for a defect found in review, not proven to be the
  reported symptom.
