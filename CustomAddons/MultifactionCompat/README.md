# Multifaction Compatibility 0.4.10

Home for fixes that exist **only because a campaign has more than one player faction**: something
(vanilla, a DLC or a Workshop mod) iterates every map, pawn, quest, letter or alert without asking
whose it is, so one player sees or acts on another colony's things. Display-only fixes count. Fixes
that would also be needed with a single player faction go to `GameplayNiceties/`, and see
`AGENTS.md` for the full placement rules.

## Version 0.4.10: Dubs Bad Hygiene stall doors

Stall doors (`Building_StallDoor`) carry the same per-faction allow toggle as the Dubs fixtures but are not vanilla
`Building_Door`s, so neither the fixture rule nor the core door rule covered them: visiting colonists could pass (no
real door) but the stall doors drew the forbidden X. `DubsHygieneVisitorFixturePatch.cs` now follows the owner's
setting for them too. Companion core change: the forbid getter that the Allow button reads now returns the same
effective answer as the overlay and pathing for buildings, so a visitor no longer sees a crossed Allow button on a door
that is drawn allowed. Build completed with no errors; live validation pending.

## Version 0.4.9: Dubs Bad Hygiene fixtures for visiting colonists

Dubs Bad Hygiene (`Dubwise.DubsBadHygiene`, Workshop) gives its toilets, latrines, basins, showers, baths and hot tubs
(`Building_AssignableFixture`) a forbid/allow toggle. Multiplayer tracks that per faction and only the builder's faction
has the fixture allowed, so a colonist of the other player faction visiting the map saw every fixture as forbidden,
could not toggle it (not their building) and had to build their own. `DubsHygieneVisitorFixturePatch.cs` adds a
postfix to `ForbidUtility.IsForbidden(Thing, Faction)`: when a *player* faction asks about a fixture owned by a
*different player* faction, the answer is the owner's own setting. The owner can still forbid a fixture to everyone.
NPC-owned or ownerless fixtures and a faction's own pawns are unchanged, as is everything outside multiplayer.
Deterministic: it reads only the owner and asking faction. Not covered: fixtures linked to a bed or restricted by gender
still apply Dubs' own assignment rules (`PawnAllowed`), as for any pawn. Build completed with no errors; live two-player
validation pending (visitor from the other faction uses your toilet; forbidding it stops them).

## Version 0.4.8: World Map in Motion caravan meetings

World Map in Motion (`WorldMapLife`, Workshop) runs its own caravan meetings and opens the dialog on every peer for
whichever faction's caravan met someone, so one player got another colony's modal meeting popup (camera jump
included), and answering it from the wrong peer desynced. Core's `ForeignCaravanDialogs` only wrapped vanilla's meeting
and demand incidents. `WorldMapLifeMeetingPatch.cs` wraps `WMLMeet.Meet` in its begin/end hooks, so the dialog is built
and tracked everywhere (option clicks still sync by owner) but only shown to the caravan's owner. `WMLMeet.Check` also
refused a new meeting while any meeting dialog was in the local window stack, which would now differ between peers; a
transpiler makes it read `ForeignCaravanDialogs.AnyPending` instead (unchanged outside multiplayer). Needs the core
build that adds `Begin`/`End`/`AnyPending`. Build completed with no errors; live two-player validation pending (a
meeting for the other faction's caravan: no popup for you, owner's Trade/Attack/Move on stays in sync).
Not covered: the attack option's long event still jumps the camera on every peer, as in vanilla.

## Version 0.4.8: faction-correct Research Reinvented progress

When Tech Advancing is installed, it changes the tech level on a shared faction Def. Two colonies using that Def can have different research progress, so the last local update could make Research Reinvented apply a different cost factor on each peer. Its research calculation now derives Tech Advancing's level from the researcher's faction's own research progress and the mod's configured rules; it does not write the shared Def or initialize missing research records. The calculation is cached per research manager and invalidated when research completion or relevant settings change.

The optional Tech Advancing rule requiring high-tech colonists is not covered: it uses a separate global pawn cache. If that rule is enabled or an original faction baseline is unavailable, the patch logs a warning and leaves the mod's original calculation in place. Other reads of the mutable faction Def are not changed. The 1.7 build and rule regression tests passed; the transpiler guard was checked against the installed method shape. Live multiplayer validation is pending.

## Version 0.4.7: Assign Animal Food policy lookups

Assign Animal Food (`nercury.AssignAnimalFood`, Workshop) stores a caravan and a tamer food-policy id on each pawn and
looks it up in whichever food-policy database is active. With several player factions that is the running
faction's, and world ticks (caravan travel) run in the spectator faction's, so the lookup missed and the mod
permanently overwrote the pawn's setting with "unset". While its three resolvers run for a pawn, the lookup now reads
the pawn's own faction database (`AssignAnimalFoodFactionPatch.cs`). Reads only; unchanged outside multiplayer or when
the active database is already the pawn's. Not covered: the colony-wide "Animal" default policy is one id for the whole
game and its getter can create a policy, so it is left alone. Build completed with no errors; live multiplayer
validation pending. Companion fixes: [Desynctegrator](../Desynctegrator/README.md) (syncing), [Gameplay
Niceties](../GameplayNiceties/README.md) (wording).

## Version 0.4.6: UI Rethemed quest reward choices

UI Rethemed - Quests runs its reward selection callback locally before quest
acceptance. The selected choice is now queued as a synchronized command before
acceptance, including when an accepter must be chosen. Both players must update
and restart. Release build succeeded; live two-player validation is pending,
including choosing a non-first reward and a reward requiring an accepter.

## Version 0.4.5: quests that name no colony belong to the colony that generated them

Quests whose parts name no colony map (a Royalty decree, which names only its asker pawn; follow-up and
pawn-only quests) had no inferable owner, so they were public: their letters and Quests-tab entries
showed for every colony.

- **General rule** (`QuestOwnerMemory.ClaimFromGeneratingContext`, run when a quest is added): a quest
  that still has no owner is claimed for `Faction.OfPlayer` while a map is being ticked or a command
  executed, i.e. while a colony's storyteller or action is acting. It never applies in the world
  context, and `Claim` only fills a missing owner, so a quest that resolves normally is never overridden.
- **Public by nature, never claimed** (`QuestOwnership.IsPublicByNature`): trade requests, `EndGame_*`
  quests, and any quest pointing at a world tile no colony owns (a site, an NPC settlement), since other
  players can reach those tiles. Each skipped quest logs one `[Multifaction Compat] ... stays public` line,
  which is the way to find types still falling through.
- **Decrees** (`DecreeQuestOwnerPatch.cs`): `IssueDecree` also claims for the asker pawn's faction, which
  covers a pawn with no map context (a caravan).
- Romance on the Rim keeps its own claim in `UpstreamCompatBridge`; both use the same fill-only `Claim`.
- Quests already generated stay as they are (no saved owner is invented for them).

Built for 1.7 with 0 errors. Not validated in game, and the smoke tests in `Tests/` are 1.6-era and were not
run: check that a decree, a refugee betrayal and a bestowing ceremony stay private to their colony, and
that site and trade quests still show for both players.

## Version 0.4.4: both We Had a Trader? alerts scoped to the viewer's colonies

`We Had a Trader?` is two alerts and a setting (no Harmony patches, no saved or simulated state), and
`WeHadATraderAlertPatch.cs` is now its complete multifaction fix. It replaces the former
`OrbitalTraderAlertPatch.cs` and adds the missing second alert:

- `Alert_OrbitalTrader` ("Orbital trader available") scanned every map for passing ships and comms
  consoles. Its report, label and tooltip are replaced by versions that only consider maps whose
  `ParentFaction` is the local faction (no per-refresh LINQ allocations; the tooltip reuses the mod's own
  `ticksToHumanTime` instead of a copy).
- `Alert_PawnTrader` ("Trader available") read trader pawns from every map (`PawnsFinder.AllMaps_Spawned`)
  and trader ships from the current map, so every player saw it for any faction's trader. Its two private
  getters (`TraderPawns`, `TraderShips`), which its label, tooltip and report all read, are filtered to
  the local faction's maps.

Each alert is patched through its own Harmony instance, so a signature change rolls back only that
alert. Display only; outside multiplayer the original code runs unchanged. Release build succeeded; live
multiplayer validation is pending: a trader visiting one player's colony must not show either alert to
the other.

## Version 0.4.3: recovery messages

In multiplayer, the viewer-dependent "no longer downed" notification uses a
local message ID and is not added to the shared message history. The notification
still appears to eligible viewers; single-player behavior is unchanged. This
addresses the extra shared ID and diagnostic event seen in recovery desyncs
#48, #50 and #51. Both peers must update and restart. The Release build succeeded; live multiplayer
validation is pending.

Currently covers:

- **Quests, letters and recruitment**: per-faction quest ownership, quest letters and sidebar alerts,
  pending offers, join offers, archive retention, owner claim API (`QuestOwnerMemory.Claim`).
- **Vanilla alerts scoped to the viewer's colonies** (`ViewerAlerts.cs`): the cultist psychic ritual
  and reimplantation alerts, plus the quest-expiry alerts in `QuestSidebarAlerts.cs`. Vanilla alerts
  that are not tied to quests or these helpers live in the core fork (`Source/Client/Alerts/`,
  `Source/Client/Patches/Alerts.cs`).
- **Third-party notifications scoped to the viewer's colonies**: `WeHadATraderAlertPatch.cs` and
  `ResearchPopupPatch.cs` (below).
- **The whole [LFS] UI Rethemed series** (`Source/UIRethemed/`), synchronized through the generic
  `StateSync` engine (section further down).
- **Optional integrations** (Events Expanded's scandalous insult, the RaidAnimalFix shared-quest hook).

Saved types keep the legacy `MultiplayerQuestFactionFix` namespace and must never be renamed (see
0.4.0). Every patch is a no-op when its mod is not installed. Needs live multiplayer validation unless
an entry says otherwise. All players must install the same version.

# Version 0.4.1: third-party notification scoping

Two third-party notifications that fired for every player, whichever colony they concerned, now only
reach the colony they concern. Both are installed explicitly after load (not through `PatchAll`), each
in its own Harmony instance, so a signature change in the other mod rolls back only that patch, and
both no-op when the mod is absent.

- `WeHadATraderAlertPatch.cs` (then `OrbitalTraderAlertPatch.cs`; the pawn-trader alert was added in 0.4.4): the `We Had a Trader?` Workshop mod's `Alert_OrbitalTrader` scans every
  map for passing ships and comms consoles, so a player saw "Orbital trader available" for a trader at
  another faction's colony. Its report, label and tooltip now only consider maps whose `ParentFaction`
  is the local faction. Display only; outside multiplayer the original code runs unchanged. Should be
  checked live: the joiner must no longer see the alert for a trader at the host's colony.
- `ResearchPopupPatch.cs` (moved here from `GameplayNiceties` 0.3.0, behavior unchanged): the
  `Triumphant Research` Workshop mod opened its completion popup for every player. The popup and its
  sound now appear only for the researching faction. Only those two local calls are replaced; the
  mod's changes to `doCompletionDialog`/`doCompletionLetter` affect shared letters and dialogs, so
  they still run identically on every client. Not covered: vanilla's own dialog for projects that
  unlock nothing, and two issues in Triumphant Research itself (a blank, erroring popup when it has no
  unlocks to show; a snooze button that is not synchronized).

`GameplayNiceties` 0.3.1 no longer contains the popup patch, so keep both addons updated together.
`ViewerAlerts.cs` was split out of `QuestSidebarAlerts.cs` (the cultist ritual and reimplantation
alerts are not quest alerts); no behavior change.

# Version 0.4.2: UI Rethemed loading-screen statue IDs

During UI Rethemed Loading Screen's deferred `RunSlice`, `CompStatue.InitFakePawn`
now uses Multiplayer's local ID scope for the rendering-only fake pawn and its
clothing, genes and hediffs. The prior override is restored even on an exception;
normal gameplay statue creation is outside this scope. This addresses the six
shared IDs consumed on only one peer in desync #40. Release build completed with zero errors; live multiplayer validation
is pending. Both players must update and restart.

# Version 0.4.0: Multifaction Compatibility (renamed) and UI Rethemed series

This mod was "Multiplayer Quest Faction Fix"; it is now **Multifaction Compatibility**, the home for
fixes that make third-party mods work in a multifaction campaign. New package id
`angelajfisher.multifactioncompat`, folder `MultifactionCompat`, assembly `MultifactionCompat`.
**Both players: disable the old mod, enable this one, keep it after Multiplayer and the UI Rethemed
mods, and restart.** Existing saves and settings carry over:

- `PendingOfferRecovery` (a saved game component) and `QuestNotificationSettings` /
  `DismissedQuestOffers` (the settings file) stay in the legacy `MultiplayerQuestFactionFix`
  namespace in `Source/LegacySavedTypes.cs` and `PendingOfferRecovery.cs`. RimWorld resolves saved
  types by full name, so those names must never change.
- The first launch copies `Mod_QuestFactionFix_QuestFactionFixMod.xml` to the new settings file name,
  so dismissed quest-offer icons stay dismissed.
- A save made with the old mod lists it as a missing mod and the new one as added; that warning is
  expected once.

Quest behavior is unchanged. New: the UI Rethemed series section below.

# Version 0.3.14: owner claim API

`QuestOwnerMemory.Claim(quest, faction)` lets another mod assign a colony as the owner of a quest
whose parts name no colony map or target, which ownership cannot infer (such quests are otherwise
public). It only fills a missing owner, so a quest that resolves normally is never overridden, and
the owner is saved and survives cleanup like any other. Call it when the quest is created, while the
generating colony's faction context is active.

The optional diplomatic marriage offer hook and its regression test were removed; no other behavior
changed. Both players must update and restart.

# Version 0.3.13: UI Rethemed - Quests

[LFS] UI Rethemed - Quests (checked against 1.3.1) lists quests without calling
`ShouldListNow`, so other colonies' quests showed up. Its `QuestData.PageOf` is
now filtered by the same ownership rule. Its dismiss/resume button wrote
`quest.dismissed` locally; that is now a synced method, including subquests.
Accepting already goes through the guarded vanilla method. Deleting a finished
quest stays local, as in vanilla Multiplayer. The mod is optional.

Bestowing ceremonies set no `mapParent`, only the pawn, so they resolved to no
owner and were public to every colony. They now belong to the faction of the
pawn receiving the title.

Quest hiding was confirmed working in game on 2026-12-07. Synced dismiss and
resume have not been separately confirmed.

# Version 0.3.11: reimplantation alert

`Alert_ReimplantationAvailable.GetReport` scans all lords on all maps for one
waiting to reimplant a xenogerm, with no faction check at all - any player's
colonist can light up another player's alert bar. Scoped the same way as the
cultist psychic ritual alert: skip maps owned by a different player colony
faction while scanning. Needs live multiplayer validation.

Limitations: same static-audit caveat as 0.3.9 - only this alert and the
cultist ritual alert are scoped; other vanilla/modded alerts that scan all
maps/lords without a faction check are not covered until checked individually.

# Version 0.3.10: Archonexus wealth and cultist ritual alerts

Archonexus wealth is checked per player faction, and wealth reminder letters go
only to eligible factions. The shared quest's existing reminder schedule remains
shared, so a faction reaching the threshold after another may receive its notice
at the next scheduled reminder. Cultist psychic ritual alerts scan past rituals
on other player factions' maps. These changes need live multiplayer validation.

Limitations: old wealth letters are not removed retroactively. The wealth
reminder is identified by its translated label, so it is sensitive to
localization changes and quest renames. Home-map evaluation relies on
Multiplayer's spectator `Map.IsPlayerHome` patch.

# Version 0.3.9: shared trade offers and quest countdowns

A trade-request destination is not automatically the quest owner when the
settlement belongs to a player colony. Explicit colony targets still take
precedence, and old incorrectly remembered trade owners are ignored. Private
quest-part sidebar alerts and quest-expiry warnings follow colony visibility;
public, ambiguous, multi-colony and shared participant alerts remain visible.
Countdown alerts are local presentation; shared quest state is not modified.

158 fixture checks passed on ARM64 and Rosetta including actual quest cached-alert
hooks, saved stale owner, ally sharing and public quest behavior. A static audit
found 95 vanilla alert classes that gather map or pawn lists, plus separate
delayed-action and mod-defined alerts; this change does not claim all are scoped.
These require individual ownership analysis and in-game validation.

# Version 0.3.8: old quest icons stay dismissed after rejoining

The current save contained 21 old NewQuestLetter icons in the active stack,
including completed and dismissed quests. Version 0.3.7 only hid spectators'
notifications; joining a colony could still restore the host snapshot's old icons.

- Historical/expired/dismissed offers and manually accepted offers no longer show
  their old "quest available" icon. Newly auto-accepted quest announcements remain
  visible. Quest outcome letters and genuine pending decisions keep their rules.
- Closing a live quest-offer icon records a local UI preference by persistent world
  ID, player faction and logical quest ID. Different letter IDs in a host snapshot
  cannot resurrect it after reconnecting. The preference survives game restarts.
- For an existing active-offer backlog (such as Mechanoid Transport), select
  Options > Mod settings > Multifaction Compatibility > **Dismiss current
  quest-offer icons** once. These quests remain available in the quest tab.

Preferences are stored in this mod's local settings, not multiplayer save data.
Another colony/world and another player's computer have independent preferences.
Simulation/catch-up removal does not write them. No letter IDs, archived letters,
quest states or shared pending decisions are deleted by the presentation filter.
Manual archive inspection still works. Dismissal does not reject the quest.
Dismissals made before this version cannot be reconstructed from the host's save;
close still-active icons once or use the bulk button. Spectator suppression remains.

The UI uses hash lookups; writes happen only on actual local dismissals, once per
bulk action. No new per-tick scans were added. Validation: 147 checks pass on each
of ARM64 and Rosetta, including the installed ally-sharing integration, historical
and live rejoin offers, logical IDs, world/faction isolation, one-click dismissal,
archive opening, simulation guards and real local-settings serialization/reload.
The native fixture uses a separate headless assembly copy and controlled UI bodies;
full in-game confirmation after restarting is still needed.

Install the same version on every player machine and restart. No core mod update
or manual save edit is required.

# Version 0.3.7: suppress spectator quest notifications

Spectators do not see quest notification buttons or automatic quest popups,
including public/ownerless offers restored during join/rejoin. Direct opening
of a quest-offer letter is guarded too. Existing saved notification backlogs are
hidden immediately; no manual dismissal or save edit is required. Colony viewers,
shared quest invitations, non-quest events and letter history retain their rules.

This is a local presentation filter. Pending decisions, letter IDs and synchronized
quest state remain intact, so switching into a colony restores its eligible offers.
The spectator check runs before quest-owner scans. Install the same version on
all peers and restart; no Multiplayer core or other addon update is needed.

Validation: 129 quest/addon checks pass on ARM64 and Rosetta, including the
installed ally-sharing integration and 11 spectator notification regressions.

# Version 0.3.6: cheaper quest context lookups

Quest ticks, signals and endings resolve owner and target map together rather
than independently scanning twice. Map-parent field readers are compiled and
cached by quest-part type; per-thread scratch lists/sets are reused and cleared
on exceptions and early enumeration disposal. Pools retain at most eight scratch
buffers per thread. Recruitment/explicit-field/look-target/creep-joiner precedence
is preserved, including private inherited map fields.

Resolved owners/targets are not cached across operations. Direct map-field edits,
part-list replacement, pawn movement, cleanup and faction transfers therefore
remain visible immediately. Reentrant target getters borrow independent buffers.
Saved historical ownership, public/shared quests and existing fixes remain intact.

Validation: 118 game-Mono checks on native ARM64 and Rosetta, including same-tick
retargeting, inherited fields, multi-colony classification, target ordering,
reentrant queries and exception cleanup. Synthetic mixed-part context lookup
runs were approximately one-third faster; this is not an in-game TPS measurement.
See native/TpsOptimizations.md in the source repository for benchmark limitations.
All players must install v0.3.6 and restart.

# Version 0.3.5: preserve ownership across quest cleanup

Records a known colony owner at quest addition and before End/CleanupQuestParts.
The optional questFactionFixOwner integer is saved with each quest. Ownership
queries first use live targets (including genuine multi-colony targets), then
the saved owner, accepter, and parent. UI queries never record new ownership.
Memory uses weak quest keys, so removed quests do not stay rooted by this addon.

Cleanup and later part removal can erase all evidence of a private target.
Previously those quests fell back to public notification routing. The recorded
owner now keeps their failure/outcome letters private; accepted participants
still receive shared outcomes and genuinely public quests remain public. This
also preserves historical quest visibility after target parts disappear.

The reported Paid Climate Adjuster (quest 357) has no parts or accepter in the
current save; its description names Nagi's colony. This version cannot infer
an authoritative owner for already-stripped legacy quests. It preserves owners
for newly generated quests and existing quests that still have target evidence
when their next cleanup/end runs. It does not rewrite descriptions or save files.

Validation: 110 checks in game Mono, including actual addon cleanup hooks with
a controlled destructive cleanup body, private letter delivery/archive routing,
real Scribe_Values save/load of the owner integer, explicit multi-colony override,
clearing stale single-owner data for multi-colony cleanup, accepted-ally outcome
routing after cleanup, and previous event/history/quest regressions. Full Unity
post-load and live multiplayer remain to be validated. All peers must install
v0.3.5 and fully restart before rehosting/rejoining.

# Version 0.3.4: private diplomatic incidents and letter history

Leo - Events' Scandalous insult changes goodwill against Faction.OfPlayer but
sends a world notification with no location/quest. Our generic world-letter
routing consequently broadcast it. The optional integration records the
incident's colony context, routes its letters to that colony, and adds the
colony name to the label. The original incident keeps its faction selection,
random draw and goodwill change. Map-targeted invocations use the map owner;
spectator-only invocations do not arbitrarily choose a player. Context restores
on exceptions. Other world/public events retain their existing routing.

Vanilla's common 200-entry archive limit lets short messages displace dismissed
letters. The latest save had 200 Message entries in each colony archive, with
only one ordinary letter in Dipper's archive. Culling now keeps separate
allowances of 200 eligible letters and 200 eligible other entries. Original
pinning and active-entry protections remain. This does not reconstruct already
culled letters; it preserves future letter history. This policy applies to all
archives while multifaction Multiplayer is active, independently of UI filters.

Validation: 100 game-Mono checks, including a 600-message flood, bounded letter
history, pinned/active protection, the installed Leo worker's Harmony entry point
with controlled incident body/delivery, world-tick routing, affected/other viewer,
spectator suppression, exception cleanup, public event delivery, and previous
quest/ally-sharing/marriage regressions. The fixture controls goodwill/incident
body execution; a live multiplayer session remains to be checked. Startup type
and field scan also passes with Workshop Multiplayer loaded first.

All players must install v0.3.4 and restart. No core Multiplayer replacement,
Workshop copies or save edits are included in this addon update.

# Version 0.3.3: quest offer entry points and acceptance

Guards quest acceptance buttons and pre-accept reward callbacks, MainTabWindow_Quests.Select and NewQuestLetter.OpenLetter, closing paths from event lists, archived notifications and stale UI that bypass ShouldListNow. Ordinary quest-associated letters now obey faction visibility too. Quest.Accept rejects foreign-colony/spectator UI actions and synchronized commands before Multiplayer switches to the quest map's faction. Synchronized checks use the command faction, never the local viewer. Automatic simulation acceptance outside UI/commands remains unchanged.

Invited allies and accepted participants can still view shared quests through list, selection and new-quest notification paths. Invitations use the sharing mod's separate participation controls; they do not authorize starting the owner's unaccepted quest. Custom actionable join/marriage decisions remain owner-only. Public/multi-colony quests remain visible.

Confirmed saved example: quest 360, Borcamgoto's EMI Field, targets Nagi's map parent 265 for both the EMI condition and item rewards. This release prevents future unauthorized acceptance; it does not undo an already accepted event or move existing rewards.

Validation: 86 game-Mono checks with controlled engine queries, including actual patched selection/opening/acceptance methods, command-faction versus local-viewer decisions, existing marriage/recruitment handling, and the installed ally-sharing implementation. Live multiplayer validation remains required. All players must install this version and fully restart before rehosting/rejoining.

# Version 0.3.1: startup compatibility correction

Removes a compiler-generated delegate field referencing an internal Multiplayer type. Prepatcher scans addon types before Multiplayer replaces its assembly, so that field prevented startup in 0.3.0. All 0.3.0 routing and pending-offer recovery behavior remains. Early type loading was checked with the workshop Multiplayer assembly, in addition to the custom-runtime regression suite. Live startup/network validation remains required.

# Version 0.3.0: actionable offers and creep-joiner recovery

Updates the existing Quest Faction Fix package; keep the same package ID and replace the old mod on BOTH peers. Restart both games and load/rejoin the host's consistent save.

- Actionable choice letters stay in the active list on every peer. Local rendering filters the list, including tooltips and bundles, without changing the shared choice-generation input. Only the owning colony sees private offer buttons or automatic popups. Informational letter routing remains unchanged.
- Creep-joiner quests can lack mapParent parts. Ownership now falls back specifically to the saved creep-outcome pawn's map, not the viewer or spectator faction.
- Creep-joiner SetFaction quest actions targeting a player/spectator faction execute using the resolved colony owner, with the original field and faction scope restored in a finalizer.
- On load (or the first connected tick), recover existing archived creep-joiner offers only when the quest remains pending, the matching pawn is alive/spawned/unrecruited/not imprisoned, the offer has not timed out, and its signals match the saved quest outcome. Reuses the exact letter and ID, correcting its archive to the owner. Does not spawn or recruit anything. Completed/rejected quests stay closed.

For the existing Close-only dialog: after both players update, reload the host save, close any old dialog and open the restored offer from the letter stack. Recovery logs `Restored pending creep-joiner offer`. If the authoritative quest is already completed, this version intentionally does not rewind it.

Validation: 56 checks pass against the game's Mono runtime and a headless game-assembly fixture, including owner/other-colony/spectator active-list consistency, recovery idempotence, stale-offer exclusions, and spectator target/context restoration. Harmony patches are installed in that fixture. Unity rendering internal-call warnings occur in the standalone harness; actual UI rendering and network clicks still require an in-game test.

Build with `python3 build.py`. The existing publicized reference assembly is used for compilation; it is not packaged. Only the addon's DLL is distributed. A backup of v0.2.0 is in dist.

# Quest behavior reference (formerly Multiplayer Quest Faction Fix)

Reference for the quest, letter and recruitment behavior this addon started with (RimWorld 1.6 era;
it still applies on 1.7). The addon does not replace Multiplayer or change its tracing
implementation. All players must enable the same addon version. Load it after Multiplayer and
Multiplayer Compatibility.

## Behavior

- Resolve quest ownership from saved player-colony targets, with the accepted
  pawn's player faction as a fallback. Multiple distinct colony targets remain public. Never use the local viewer or temporary
  spectator context to assign an owner.
- Fix Multiplayer's asynchronous quest-map lookup: `Map.IsPlayerHome` is checked
  in the target colony's context, including during spectator-context loading.
- Run colony-owned quest ticks, guest join-offer creation and recruitment signals
  in the target faction's context. For guest offers, match the specific accepted
  signal to its `QuestPart_JoinPlayer` map. Restore faction context in finalizers,
  including on exceptions. Recruitment protection also applies without async time.
- Restore owner context for external quest signals and quest endings, including failures.
- Route private outcome letters to their owner and accepted shared-quest participants.
  Public quest letters and untargeted world notifications reach all colonies; letters
  with colony map targets reach those colonies. Each archive gets a distinct letter
  object/ID. Quest effects run once; only notification records are copied.
- Automatically hide quests owned by another player colony from the quest list.
  Public quests without a known player-colony owner stay visible. Vanilla quest-tab
  filters (available/active/historical, hidden and dismissed) remain in effect.

### Shared quests / Invite ally

The installed Desync Fix for Multiplayer mod's `SharedQuestListVisibility` postfix
runs after this addon's owner filter. It restores visibility for both pending
invitees and accepted participants, while preserving vanilla hidden/tab rules.
Being allied without an invitation does not expose another colony's private quest.
Sharing visibility does not change the quest's target/recruitment faction.
This interaction is verified against the actual installed sharing implementation;
there is no hard dependency on that mod. An optional reflection bridge checks
accepted participants for outcome-letter delivery. Actionable recruitment choices
remain with their owner.

This addresses the observed Banbreiioba / "Olga's Dusty Nomads" case: quest 233
targets faction 20's Gray Cadueton settlement, but its join letter was archived
under spectator faction 21. Multiplayer resolves synchronized letter actions in
the current faction's archive, explaining the inert buttons for the colony player.
Vanilla `QuestPart_JoinPlayer` then recruits to the current `Faction.OfPlayer`.

Version 0.3.0 also restores still-pending creep-joiner offers as described above. It does not undo completed recruitment decisions. No save-file schema is added.
New offers/recruitment that require a context correction write a diagnostic line
with the quest/signal and destination faction to `Player.log`.

## Install and build

Build and install it like any other addon: the build command in `AGENTS.md` ("Build and validate")
with `-p:RimWorldVersion=1.7`, then copy `1.7/Assemblies/MultifactionCompat.dll`, `About/About.xml`
and this README into `RimWorld/Mods/MultifactionCompat`, and restart the game on every player's
machine. The addon works with the existing Multiplayer build rather than shipping another copy of
Multiplayer, its API or Harmony.

## Tests (1.6-era Mono harness)

`Tests/` holds the headless smoke tests (`MultifactionCompatSmoke.csproj`, `PrepareFixture/`). They
were written for 1.6's Mono runtime and run through the repository's `native/tests/mono-host.c`
runner; they have not been ported to 1.7's CoreCLR, so treat their pass counts below as historical.
CI (`.github/workflows/multifaction-compat.yml`) only compiles them.

The 21 core checks covered real patched map lookup and quest-list methods, spectator-versus-colony
ownership, public quests, recruitment context, and restoration after normal and exceptional exits.
Actual pawn recruitment and UI clicks still need an in-game test with a new guest offer and both a
colony player and spectator online. Passing the installed `RaidAnimalFix_Filters.dll` path as the
runner's last argument ran four more integration checks (pending invitation, accepted participation,
hidden-quest rules, uninvited nonparticipant filtering) against the actual sharing registry.

## UI Rethemed series

Multiplayer support for the [LFS] UI Rethemed mod series (Core, Work, Schedule, History, Quests,
Relationships, Loading Screen), RimWorld 1.7. Code: `Source/UIRethemed/`. Added in 0.4.0.

### Why it exists

Vanilla Multiplayer syncs the *vanilla* UI's calls (`SetPriority`,
`SetAssignment`, ...). The UI Rethemed mods add their own saved state and
per-machine settings and edit them with plain dictionary writes. The
simulation reads that state, so an edit that exists on only one machine makes
the two machines pick different jobs and desync. Seen in practice: a joiner set
"pruning" to priority 1 in the Work tab; the host's pawn sowed while the
joiner's pruned (first mismatch at the pawn's job choice, tick 27089345), and
the joiner's change was lost on the rejoin.

### How the sync works (`Source/UIRethemed/Sync/`)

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

### Per-mod review (reviewed 2026-12-12)

| Mod (version reviewed) | What it writes | Handling |
| --- | --- | --- |
| **Work** 1.10.0 | Per-task priorities (`TaskPriorities`), hourly schedules (`WorkSchedules`), roles and priority scale (`WorkRoles`), max/default/burning/interested priority (per-machine config read by the simulation) | Channels `work.tasks`, `work.hours`, `work.roles`, `work.settings`. Its UI-time `Tasks.Reorder` (ends the pawn's current job from UI code) is skipped and re-run on apply. `WorkRoles.LoadedGame` rescales every pawn on load using the local max, so shared settings are adopted before it runs. Normal numbered priorities already sync through `SetPriority`. |
| **Schedule** 1.5.0 | Only `Pawn_TimetableTracker.SetAssignment` and `AreaRestrictionInPawnCurrentMap`, both already synced by Multiplayer | Schedule data is safe. Fixed the mod's feedback: it checks "did the hour change?" right after a call that is only queued, so undo history, the confirm sound and template matching never saw the edit. `SchedulePatches` counts a queued edit as a change. |
| **Core** 1.40.1 | Allowed-area window and area picker use vanilla `Area.Invert/Delete`, `TryMakeNewAllowed` and the area setter | Already synced by Multiplayer; nothing to add. `TrendBook` only samples for graphs (observation-only). |
| **Quests** 1.3.1 | Reward choice, `Quest.Accept`, `dismissed` and `hiddenInUI` | Reward choices and dismiss/ownership are handled by `UiRethemedQuestsPatch`. `hiddenInUI` for finished quests is display-only. |
| **History** 1.3.0 | Harmony postfixes on `Thing.TakeDamage`, `Pawn.Kill`, `IncidentWorker.TryExecute`, `Kidnap` record combat/work history | Observation-only: no RNG use, no writes to simulation objects. Listed in `ComponentAudit`. |
| **Relationships** 1.1.1 | Display only | Nothing to sync. |
| **Loading Screen** 1.6.0 | Replaces how the loading window is drawn and slices post-load work across frames | No game state. Not reviewed for interaction with Multiplayer's join-point timing; if a join point stalls, check this first. |

None of the seven mods uses `Rand` outside the UI.

### Priority settings: shared max, per-faction starting priorities

The Work mod's priority settings are per-machine config, but the simulation reads them.

- **`maxPriority` is shared.** The host's value is saved into the game (`SharedSettings` game
  component) and every player is forced onto it, including on rejoin. The scale itself (how stored
  priorities are read, the rescale on load, schedule clamping) has to be one number for the whole game.
  A change made in the settings window goes through the same sync (the slider snaps back until the
  command arrives).
- **`defaultPriority`, `burningPriority`, `interestedPriority` are per faction.** They only decide the
  starting priorities of a new colonist, and the simulation reads them in one place
  (`Priorities.StartFor`, from the mod's `EnableAndInitialize` postfix). Each player's own config is
  published for their own faction through the sync engine (first session frame, and on every edit), so
  every peer holds the same per-faction table. While `StartFor` runs, the live settings are switched to
  the new colonist's faction's values and restored afterward. A faction that has not published yet uses
  the host's values; everything else is untouched, so a player's own config is never overwritten.
- A non-host never seeds anything and never applies values it did not get from a host's seed.
- Saved keys: `work.settings.maxPriority`, `work.settings.{default,burning,interested}Priority` (the host's,
  the fallback), `work.settings.f{factionId}.{default,burning,interested}Priority`.
- Not verified in a live session: which faction a freshly recruited colonist has when `EnableAndInitialize`
  runs. If it is wrong, new colonists get the fallback values (still identical on every peer) instead of
  their colony's.

Removing this addon from a save that already holds `SharedSettings` logs a
"could not find class" error on load (harmless, same as other addons' saved
components).

### Startup audit

`ComponentAudit` lists UI Rethemed's saved components at startup and warns
about any that is neither synced nor reviewed observation-only, so a future UI
Rethemed feature cannot quietly become another desync source. Bindings to the
Work mod are by name; if an update renames something, the log says which
member is missing and that the channel is off (an `Error`, not a silent skip).

### Limitations / known gaps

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

### Validation status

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
