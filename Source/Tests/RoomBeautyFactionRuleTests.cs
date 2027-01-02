using Multiplayer.Client;
using NUnit.Framework;

namespace Multiplayer.Tests;

public class RoomBeautyFactionRuleTests
{
    [Test]
    public void RoomBeautyUsesMapOwnerForEitherPlayersView()
    {
        var mapOwner = new object();
        var spectator = new object();
        Assert.That(RoomBeautyFactionRule.Select(mapOwner, spectator, true), Is.SameAs(mapOwner));
        Assert.That(RoomBeautyFactionRule.Select(mapOwner, spectator, false), Is.SameAs(spectator));
    }
}
