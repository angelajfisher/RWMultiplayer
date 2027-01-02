namespace Multiplayer.Client;

// Pure decision for DoorVisitorForbiddenPatch, kept free of game types so Source/Tests can link it.
public static class DoorVisitorRule
{
    // Multiplayer tracks forbid state per faction, and a door is only "allowed" for the faction that built
    // it, so another player faction's colonists treat every door on that faction's map as forbidden and
    // cannot path through. Vanilla already lets non-hostile factions open doors (GenAI.MachinesLike), so
    // only the forbid toggle is wrong. For a different, non-hostile player faction, defer to the owner's
    // own setting: allowed unless the owner forbids it. Hostile factions, NPC-owned and ownerless doors
    // are untouched.
    public static bool FollowsOwner(bool forbidden, bool askerIsPlayer, bool ownerIsPlayer, bool sameFaction, bool hostile) =>
        forbidden && askerIsPlayer && ownerIsPlayer && !sameFaction && !hostile;
}
