# Multiplayer Ideology Faction Fix

Separates selected ideology mechanics by player faction in RimWorld multiplayer. It is intended for games where multiple colonies share an ideology but should manage their own followers and roles.

Requires Ideology, Harmony, and Multiplayer. Install the same version on every player’s computer, enable it after Multiplayer, and restart RimWorld.

## Fixes

- **Follower counts and obligations:** Counts believers for each faction separately, including eligible colonists on its maps and in caravans. Slaves, quest lodgers, cryptosleep pawns, and other factions’ pawns do not count toward that faction’s requirements.
- **Single-holder roles:** Gives each player faction its own role holder, activation state, and abilities. Assigning a shared ideology’s role in one colony does not displace another colony’s holder.
- **Multi-holder roles:** Scopes role capacity and vacancy checks to the faction’s own members.
- **Pawn abilities and rituals:** Evaluates pawn-facing role checks using the pawn’s faction and builds the ritual role-selection list from the current ritual’s ideology and colony.
- **Tree damage and memories:** Tracks player-responsible tree destruction by map and faction, and routes the associated ideology mood effects to the relevant colony. Natural tree deaths still follow the original responsibility rules.
- **Loading and rejoins:** Avoids recalculating role activity while pawn lists are incomplete, so roles are not spuriously deactivated during reconstruction.

## Follower-count performance

The mod keeps a saved index of follower counts by faction and ideology, which is included in multiplayer join-point snapshots. Known pawn and map transitions invalidate the index, and an hourly reconciliation catches other changes. UI reads do not rebuild shared simulation state. Uncovered mod-specific changes can remain stale until the next reconciliation; see [FollowerIndex.md](FollowerIndex.md) for the mapped events and limitations.

## Saves and scope

Existing role holders migrate to their own factions. Holders already overwritten before installing the mod cannot be recovered. Old tree history has no responsible-faction information, so it is retained only for the original map owner; existing memories are not removed. Keep the mod installed on all peers while using its additional role state.

Ideology definitions, memes, precepts, reformation, and some ritual or mod-specific trackers remain shared. Single-player and single-faction gameplay retain vanilla behavior. The follower index has managed regression coverage, but actual save/rejoin behavior, compatibility with other mods, and multiplayer performance still need in-game verification.
