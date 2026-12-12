using System.Collections.Generic;
using Verse;

namespace MultifactionCompat.UIRethemed;

/// <summary>
/// Saved copy of the UI Rethemed settings the simulation reads. Those settings normally live in each
/// player's own config file, so two players with different values simulate different games. This
/// component rides along in the save (and therefore the join-point snapshot), which makes the host's
/// values the agreed ones for everybody who joins.
/// </summary>
public class SharedSettings : GameComponent
{
    public Dictionary<string, string> values = new();
    public bool seeded;

    public SharedSettings(Game game) { }

    public static SharedSettings Instance => Current.Game?.GetComponent<SharedSettings>();

    public override void ExposeData()
    {
        Scribe_Collections.Look(ref values, "values", LookMode.Value, LookMode.Value);
        Scribe_Values.Look(ref seeded, "seeded");
        values ??= new Dictionary<string, string>();
    }
}
