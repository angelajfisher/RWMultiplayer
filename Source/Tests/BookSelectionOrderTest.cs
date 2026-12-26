using System.Linq;
using Multiplayer.Client;
using NUnit.Framework;

namespace Multiplayer.Tests;

public class BookSelectionOrderTest
{
    [Test]
    public void DifferentCandidateOrdersGiveTheSameBookAtEachRandomIndex()
    {
        int[] host = [17, 30, 12, 22, 7];
        int[] joiner = [17, 12, 22, 30, 7];

        var hostOrder = BookSelectionOrder.Order(host, x => x);
        var joinerOrder = BookSelectionOrder.Order(joiner, x => x);
        Assert.That(hostOrder, Is.EqualTo(joinerOrder));
        Assert.That(hostOrder, Is.EqualTo(new[] { 7, 12, 17, 22, 30 }));
        Assert.That(host, Is.EqualTo(new[] { 17, 30, 12, 22, 7 }));
    }
}
