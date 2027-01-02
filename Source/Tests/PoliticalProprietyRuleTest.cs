using Multiplayer.Client;
using NUnit.Framework;

namespace Multiplayer.Tests;

public class PoliticalProprietyRuleTest
{
    [Test]
    public void PlayerFactionPawnMayUseAnotherPlayerFactionsThings() =>
        Assert.That(PoliticalProprietyRule.Proper(false, thingFactionIsPlayer: true, pawnFactionIsPlayer: true), Is.True);

    [Test]
    public void NpcFactionAndOwnerlessThingsStayImproperForPlayerPawns() =>
        Assert.That(PoliticalProprietyRule.Proper(false, thingFactionIsPlayer: false, pawnFactionIsPlayer: true), Is.False);

    [Test]
    public void NonPlayerPawnsAreNotAffected()
    {
        Assert.That(PoliticalProprietyRule.Proper(false, true, false), Is.False);
        Assert.That(PoliticalProprietyRule.Proper(false, false, false), Is.False);
    }

    [Test]
    public void VanillaAcceptanceIsNeverRevoked() =>
        Assert.That(PoliticalProprietyRule.Proper(true, false, false), Is.True);
}
