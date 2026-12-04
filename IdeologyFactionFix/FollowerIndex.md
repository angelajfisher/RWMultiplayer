# Follower index and invalidation

The index is a `GameComponent`; its counts, dirty bit, and last reconciliation
tick are written into saves and multiplayer join-point snapshots. It aggregates
the same `PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive` list and
uses the same eligibility predicates as the original faction count. Only shared
simulation or synchronized commands can invalidate or rebuild it. UI reads
cannot initialize or rebuild shared state. A dirty UI read uses the original
fresh scan. Loading and nested mutation scopes bypass the index entirely.

Verified vanilla entry points used for invalidation:

| Change | Entry points |
| --- | --- |
| Ideology, guest and slave status | `Pawn_IdeoTracker.SetIdeo`, `Pawn_GuestTracker.SetGuestStatus` |
| Faction, death and map presence | `Pawn.SetFaction`, `Kill`, `SpawnSetup`, `DeSpawn`, `Destroy`; `MapPawns.RegisterPawn` and `DeRegisterPawn` |
| Map and caravan lifecycle | `Game.AddMap`, `DeinitAndRemoveMap`; `Caravan.AddPawn` and `RemovePawn` |
| Travelling transporters | `TravellingTransporters.AddTransporter`; addition/removal of caravans and travelling transporters to/from `WorldObjectsHolder` |
| Cryptosleep | `Building_CryptosleepCasket.TryAcceptThing` and `EjectContents` |

This is not an exhaustive hook set for arbitrary mods or held-pawn transfers.
Quest-lodger status, uncommon holder changes, and custom implementations can
remain stale until the deterministic 2500-world-tick reconciliation. Changes
made outside synchronized simulation are not written into the shared index.
During an active mutation the original scan is used, including nested changes;
the index becomes dirty again when the outermost method returns.

The managed fixture exercises grouping, exclusion rules, nested mutations,
UI-versus-simulation access, snapshots represented by a Scribe stub, and the
hourly schedule. Real game serialization, Harmony hooks, save/rejoin behavior,
desync resistance, and raid performance require in-game verification.
