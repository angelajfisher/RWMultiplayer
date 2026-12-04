using Multiplayer.Common;

namespace Tests;

public class BacklogCaptureTest
{
    [Test]
    public void ReportsTimeWeightedBacklogAndThresholds()
    {
        var capture = new BacklogCapture();
        capture.Sample(3, 10); capture.Sample(7, 11); capture.Sample(40, 13);
        capture.Sample(90, 14); capture.Sample(91, 15); capture.End(16);
        Assert.Multiple(() => {
            Assert.That(capture.First, Is.EqualTo(3)); Assert.That(capture.Last, Is.EqualTo(91));
            Assert.That(capture.Min, Is.EqualTo(3)); Assert.That(capture.Max, Is.EqualTo(91));
            Assert.That(capture.Seconds, Is.EqualTo(6)); Assert.That(capture.WeightedSteps, Is.EqualTo(238));
            Assert.That(capture.SecondsAt7, Is.EqualTo(5)); Assert.That(capture.SecondsAt40, Is.EqualTo(3));
            Assert.That(capture.SecondsAt90, Is.EqualTo(1));
        });
    }

    [Test]
    public void GapsAreExcludedAndRepeatedEndDoesNotAccumulate()
    {
        var capture = new BacklogCapture(); capture.Sample(5, 0); capture.End(2); capture.End(10);
        capture.Sample(8, 20); capture.End(21);
        Assert.That(capture.Seconds, Is.EqualTo(3));
        Assert.That(capture.WeightedSteps, Is.EqualTo(18));
    }
}
