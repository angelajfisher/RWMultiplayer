using System;
using System.Collections.Generic;

namespace Multiplayer.Common;

// Local diagnostics only. The latest state is tracked independently for each
// UI phase and map; repeated identical samples do not fill the bounded log.
public sealed class UiContextCapture(int maxChanges = 512)
{
    public readonly record struct State(int currentFaction, int realFaction, int map, int mapFaction,
        int counterIdentity, int counterFaction, int designationFaction, int nonzeroResources,
        long resourceUnits, long edibleUnits, int selectedThing, int selectedFaction, int stackDepth, int alert);
    public readonly record struct Change(string phase, int frame, double seconds, State state);
    private readonly Dictionary<(string, int), State> previous = new();
    private readonly List<Change> changes = new();
    public IReadOnlyList<Change> Changes => changes;
    public int Dropped { get; private set; }
    public int Samples { get; private set; }
    public void Sample(string phase, int frame, double seconds, State state)
    {
        Samples++;
        var key = (phase, state.map);
        if (previous.TryGetValue(key, out var old) && old.Equals(state)) return;
        previous[key] = state;
        if (changes.Count < maxChanges) changes.Add(new Change(phase, frame, seconds, state));
        else Dropped++;
    }
}
