using Multiplayer.Common;

namespace Tests;

public class UiContextCaptureTest
{
    private static UiContextCapture.State State(int map = 1, int faction = 2, int food = 10) =>
        new(faction, 2, map, 2, 5, 2, 2, 3, 20, food, 7, 2, 0, -1);
    [Test] public void KeepsOnlyChangesForEachPhaseAndMap()
    {
        var capture = new UiContextCapture();
        capture.Sample("resource", 1, 0, State()); capture.Sample("resource", 2, 1, State());
        capture.Sample("gizmo", 2, 1, State()); capture.Sample("resource", 2, 1, State(map: 2));
        capture.Sample("resource", 3, 2, State(faction: 3));
        Assert.That(capture.Samples, Is.EqualTo(5)); Assert.That(capture.Changes.Count, Is.EqualTo(4));
        Assert.That(capture.Changes[3].state.currentFaction, Is.EqualTo(3));
    }
    [Test] public void CapsChangesAndCountsDroppedEntries()
    {
        var capture = new UiContextCapture(1);
        capture.Sample("resource", 1, 0, State()); capture.Sample("resource", 2, 1, State(food: 11));
        capture.Sample("resource", 3, 2, State(food: 11)); capture.Sample("resource", 4, 3, State(food: 12));
        Assert.That(capture.Changes.Count, Is.EqualTo(1)); Assert.That(capture.Dropped, Is.EqualTo(2));
    }
}
