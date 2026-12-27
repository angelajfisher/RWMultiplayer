using Multiplayer.Client;
using NUnit.Framework;

namespace Multiplayer.Tests;

public class ChairFactionRuleTest
{
    [Test]
    public void PawnOfAnotherPlayerFactionMayUseAPlayerFactionsChairs()
    {
        // The multifaction bug: pawn.Faction is a player faction (an arrested colonist or a visitor
        // from the other player) and the chair belongs to a different player faction.
        Assert.That(ChairFactionRule.BlocksChair(pawnFactionIsPlayer: true, chairFactionIsPlayer: true), Is.False);
    }

    [Test]
    public void PlayerFactionPawnStillCannotUseNpcOrOwnerlessChairs()
    {
        Assert.That(ChairFactionRule.BlocksChair(pawnFactionIsPlayer: true, chairFactionIsPlayer: false), Is.True);
    }

    [Test]
    public void NonPlayerFactionPawnIsNeverBlockedByThisCheck()
    {
        Assert.That(ChairFactionRule.BlocksChair(false, false), Is.False);
        Assert.That(ChairFactionRule.BlocksChair(false, true), Is.False);
    }
}
