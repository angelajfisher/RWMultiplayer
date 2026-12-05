using Verse;

namespace PerformanceOptimizerMultiplayerFix;

// Saved in the shared world; never use per-machine ModSettings in simulation.
public sealed class OptimizationControls : GameComponent
{
    private readonly Game owner;
    private static Game cachedGame;
    private static OptimizationControls cached;
    public bool raidWait = true;
    public bool movement = true;
    public OptimizationControls(Game game) { owner = game; }
    public override void ExposeData()
    {
        if (Scribe.mode == LoadSaveMode.LoadingVars) { cachedGame = null; cached = null; }
        Scribe_Values.Look(ref raidWait, "raidWait", true);
        Scribe_Values.Look(ref movement, "movement", true);
    }
    public override void FinalizeInit()
    {
        if (ReferenceEquals(owner, Verse.Current.Game)) { cachedGame = owner; cached = this; }
    }
    public static OptimizationControls Current
    {
        get
        {
            var game = Verse.Current.Game;
            if (!ReferenceEquals(game, cachedGame)) { cachedGame = game; cached = null; }
            if (game == null) return null;
            return cached ??= game.GetComponent<OptimizationControls>();
        }
    }
    public static void SetOptions(bool raid, bool move)
    {
        var settings = Current;
        if (settings == null) return;
        settings.raidWait = raid;
        settings.movement = move;
    }
}
