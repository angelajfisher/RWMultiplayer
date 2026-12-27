namespace Multiplayer.Client;

// Pure decision for ChairFactionPatch, kept free of game types so Source/Tests can link it.
public static class ChairFactionRule
{
    // Vanilla refuses a chair owned by another faction when the pawn's own faction is the player's.
    // It assumes the only player-faction pawns on a map belong to that map's one player faction, so it
    // only ever stops colonists using NPC-faction or ownerless furniture. With several player factions
    // it also refuses the other player's furniture to anyone from a different player faction (visitors,
    // arrested colonists who keep their original faction). Treat another player faction's pawn like a
    // guest of that faction: it may use that faction's chairs. Furniture owned by an NPC faction or by
    // nobody stays off limits exactly as in vanilla.
    public static bool BlocksChair(bool pawnFactionIsPlayer, bool chairFactionIsPlayer) =>
        pawnFactionIsPlayer && !chairFactionIsPlayer;
}
