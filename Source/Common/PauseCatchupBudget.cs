namespace Multiplayer.Common;

// Limits additional, client-local simulation work while a pause is pending.
public static class PauseCatchupBudget
{
    public const int MaxMilliseconds = 12;
    public const int MaxSteps = 32;

    public static bool CanStep(bool catchingUp, bool frozen, bool blocked, int timer, int tickUntil, int steps, long elapsedMilliseconds) =>
        catchingUp && !frozen && !blocked && timer < tickUntil && steps < MaxSteps && elapsedMilliseconds < MaxMilliseconds;
}
