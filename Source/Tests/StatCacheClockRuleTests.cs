using Multiplayer.Client;
using NUnit.Framework;

namespace Multiplayer.Tests;

public class StatCacheClockRuleTests
{
    [TestCase(66997544, 66993838, false)]
    [TestCase(66993838, 66993838, true)]
    [TestCase(66993837, 66993838, true)]
    [TestCase(-66993838, 66993838, false)]
    public void SimulationRejectsInterfaceAndFutureClockEntries(int cachedTick, int currentTick, bool expected)
    {
        Assert.That(StatCacheClockRule.CanUseInSimulation(cachedTick, currentTick), Is.EqualTo(expected));
    }
}
