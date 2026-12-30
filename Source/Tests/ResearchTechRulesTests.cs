using MultifactionCompat;
using NUnit.Framework;

namespace Multiplayer.Tests;

public class ResearchTechRulesTests
{
    [Test]
    public void EachFactionUsesItsOwnCompletedResearch()
    {
        int[] total = [0, 0, 4, 4, 4, 4, 4, 0];
        int[] spacer = [0, 0, 4, 4, 4, 0, 0, 0];
        int[] ultra = [0, 0, 4, 4, 4, 4, 0, 0];
        Assert.That(ResearchTechRules.Level(total, spacer, 2, 1, 0, 1), Is.EqualTo(5));
        Assert.That(ResearchTechRules.Level(total, ultra, 2, 1, 0, 1), Is.EqualTo(6));
    }

    [Test]
    public void CompletedTechnologiesAndConfiguredBaseAreHandled()
    {
        int[] total = [0, 0, 2, 2, 0, 0, 0, 0];
        int[] all = [0, 0, 2, 2, 0, 0, 0, 0];
        Assert.That(ResearchTechRules.Level(total, all, 2, 1, 0, 50), Is.EqualTo(4));
        Assert.That(ResearchTechRules.Level(new int[8], new int[8], 4, 1, 0, 50), Is.EqualTo(4));
    }
}
