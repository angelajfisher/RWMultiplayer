namespace Multiplayer.Client;

// Pure decision for PoliticalProprietyPatch, kept free of game types so Source/Tests can link it.
public static class PoliticalProprietyRule
{
    // Vanilla's IsPoliticallyProper only lets a pawn use a thing owned by its own faction (or its host
    // faction), or by nobody. With several player factions that refuses every recreation building, joy
    // item and book of the other player faction to that faction's visiting colonists. Treat another player
    // faction's thing like a host's: usable by any player faction's pawn. NPC-faction things stay
    // improper exactly as in vanilla.
    public static bool Proper(bool vanillaResult, bool thingFactionIsPlayer, bool pawnFactionIsPlayer) =>
        vanillaResult || (thingFactionIsPlayer && pawnFactionIsPlayer);
}
