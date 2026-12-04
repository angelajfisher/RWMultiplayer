using Multiplayer.Common;

namespace Tests;

public class PauseCatchupBudgetTest
{
    [Test] public void OnlyRunsWhilePendingAndWithinEveryLimit()
    {
        Assert.That(PauseCatchupBudget.CanStep(true, false, false, 8, 10, 0, 0), Is.True);
        Assert.That(PauseCatchupBudget.CanStep(false, false, false, 8, 10, 0, 0), Is.False);
        Assert.That(PauseCatchupBudget.CanStep(true, true, false, 8, 10, 0, 0), Is.False);
        Assert.That(PauseCatchupBudget.CanStep(true, false, true, 8, 10, 0, 0), Is.False);
        Assert.That(PauseCatchupBudget.CanStep(true, false, false, 10, 10, 0, 0), Is.False);
        Assert.That(PauseCatchupBudget.CanStep(true, false, false, 8, 10, PauseCatchupBudget.MaxSteps, 0), Is.False);
        Assert.That(PauseCatchupBudget.CanStep(true, false, false, 8, 10, 0, PauseCatchupBudget.MaxMilliseconds), Is.False);
    }
}
