using Multiplayer.Client;
using NUnit.Framework;

namespace Multiplayer.Tests;

public class DoorVisitorRuleTest
{
    [Test]
    public void NonHostileVisitingPlayerFactionFollowsOwner() =>
        Assert.That(DoorVisitorRule.FollowsOwner(true, true, true, false, false), Is.True);

    [Test]
    public void HostilePlayerFactionStaysForbidden() =>
        Assert.That(DoorVisitorRule.FollowsOwner(true, true, true, false, true), Is.False);

    [Test]
    public void OwnFactionNpcOwnerAndNonPlayerAskerUnchanged()
    {
        Assert.That(DoorVisitorRule.FollowsOwner(true, true, true, true, false), Is.False);
        Assert.That(DoorVisitorRule.FollowsOwner(true, true, false, false, false), Is.False);
        Assert.That(DoorVisitorRule.FollowsOwner(true, false, true, false, false), Is.False);
    }

    [Test]
    public void NotForbiddenStaysNotForbidden() =>
        Assert.That(DoorVisitorRule.FollowsOwner(false, true, true, false, false), Is.False);
}
