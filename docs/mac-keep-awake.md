# Keeping the Mac awake during multiplayer sessions

Everything here is current. `AGENTS.md` points to this file and keeps only the one rule agents must not miss
(rebuild the `RimWorld Multiplayer.app` copy after every Steam RimWorld update).

macOS independently throttles a backgrounded/unfocused process (App Nap)
and lets the display/system sleep, regardless of Unity's own
`Prefs.RunInBackground`/`Application.runInBackground` (patched in
`Source/Client/EarlyPatches/SettingsPatches.cs` and
`Source/Client/Session/MultiplayerSession.cs`'s `ReapplyPrefs`) - that
setting only stops Unity's own pause-on-focus-loss behavior, not the OS
from throttling/sleeping. A long join-point save/reload or desync wait can
stall while the window is minimized or occluded, and the whole system can
sleep mid-session, unless something else actively prevents it.

**The gotcha that makes this non-obvious**: RimWorld's own process
relaunches itself under a brand-new, detached PID during startup
(Steamworks/GPU init passes `-WaitForExitingPid=<old>` to the new
instance), and that relaunched process is reparented to `launchd` - it is
NOT a child of whatever launched the original one. So a `caffeinate`
assertion tied to the original process's lifetime (`exec caffeinate ...
RimWorld`, or anything else relying on process ancestry/exec-chaining) is
released the moment that first process exits for the relaunch - before the
actual long-running game session even starts. The fix is a background loop
that re-resolves the binary's current PID via `pgrep -f` and attaches an
independent `caffeinate -d -i -s -u -w <pid>` to it each time that PID
changes (`-w` waits on an arbitrary PID, no parent/child relationship
required), until no matching process remains. See
`artifacts/launch-rimworld-multiplayer.sh` for the working implementation.

**Host setup**: `artifacts/launch-rimworld-multiplayer.sh` is wired
directly into Steam's own Launch Options (`"<path>" %command%`) - edit it
in place; there is no separate install/copy step. It also re-asserts
`NSAppSleepDisabled` on `RimWorld Multiplayer.app`'s `Info.plist` every
launch, since Steam's own update/integrity checks can silently revert that
flag.

**Joiner setup**: `artifacts/RimWorld-Multiplayer-setup.zip` bundles an
installer (`Install RimWorld Multiplayer.command`) that does the
equivalent setup on a machine that doesn't have this repo. It deliberately
creates a **separate, ad-hoc re-signed copy** of `RimWorld.app`
(`RimWorld Multiplayer.app`, with a fresh Mach-O UUID per architecture)
rather than patching the player's real `RimWorld.app`'s `Info.plist` in
place - modifying an already-signed app bundle's `Info.plist` can
invalidate its code signature and trip Gatekeeper/Library Validation,
which editing a throwaway copy instead avoids entirely. Keep both files in
sync: if you fix something in one, apply the same fix to the other's
embedded wrapper script before resending it.

**After every Steam RimWorld update, rebuild the copy**:
`RimWorld Multiplayer.app` is a one-time clone, so Steam never updates it. A
stale copy runs an old game binary that can resolve `Data/` and `Mods/`
differently from the new build. 1.7.5041 moved the data root from beside the
`.app` (`RimWorld/Data`) to inside it (`RimWorld.app/Data`); the stale copy then
loaded no Core/DLC defs and black-screened at startup, with thousands of
`Could not find parent node named BuildingBase`-style errors and an empty
`RimWorld/Data` in `Player.log`. Quit the game and run
`./refresh-multiplayer-app.sh` (it refuses to run while
the game is open). It re-clones `RimWorld.app`, re-applies the plist/UUID/
ad-hoc-signing steps, adds a `Mods -> ../Mods` symlink inside the copy (the new
build looks for `Mods/` next to `Data/`), and moves the old copy to
`~/Library/Application Support/RimWorld-Multiplayer-app-backups/`. The joiner
needs the same rebuild, and both peers must run the same game build.
`artifacts/RimWorld-Multiplayer-setup.zip`'s installer predates the `Mods`
symlink and refuses to run over an existing copy, so it does not cover this.
If `Player.log`'s `Version:` line is older than `RimWorld.app/Version.txt`, this
is the first thing to check.

**For any future installer/wrapper of this kind** (not just this specific
fix): follow both patterns above rather than rediscovering them - make a
separate re-signed copy instead of touching a signed app bundle in place,
and track the target process by PID (`pgrep -f` + `caffeinate -w`) rather
than by process ancestry, since RimWorld's self-relaunch breaks any
ancestry-based approach. Also detect the Mac's actual CPU architecture
rather than hardcoding `arch -arm64` (that fails outright on an Intel Mac),
and do it with `sysctl -n hw.optional.arm64` (`1` on Apple Silicon), **not**
`uname -m`: if Steam or the script runs under Rosetta, `uname -m` reports
`x86_64` and the game silently runs translated at about half speed (seen on the
joiner: `Architecture: X64` in the render profile, "Intel" in Activity Monitor's
Kind column).

**A joiner whose wrapper predates this fix** needs the one-line change in
`launch-rimworld-multiplayer.sh` (next to `RimWorld.app`): replace
`if [ "$(uname -m)" = "arm64" ]; then` with
`if [ "$(/usr/sbin/sysctl -n hw.optional.arm64 2>/dev/null || echo 0)" = "1" ]; then`,
then relaunch. Check afterwards that Activity Monitor's Kind says "Apple".

**Saves stalling while the window is hidden is a separate, in-game cause.**
Keeping the Mac awake does not fix it. RimWorld 1.7 (the Waylith engine, not
Unity) keeps running updates for a hidden window but draws no GUI, and a
synchronous long event with a loading message waits until that message has
been drawn. `RunUndrawnLongEvents` in `Source/Client/Patches/LongEvents.cs`
releases that wait during multiplayer. `Rendering resumed after N s
minimized` in the log only means nothing was drawn (not necessarily
Dock-minimized, and not that the game was frozen).
