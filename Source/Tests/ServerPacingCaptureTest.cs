using Multiplayer.Common;

namespace Tests;

public class ServerPacingCaptureTest
{
    [Test]
    public void WeightsValuesByElapsedTimeAndExcludesInvalidIntervals()
    {
        var capture = new ServerPacingCapture();
        capture.Sample(0, 0); capture.Sample(20, 1); capture.Sample(40, 3);
        capture.Sample(double.NaN, 4); capture.Sample(30, 8); capture.End(9); capture.End(12);
        Assert.Multiple(() => {
            Assert.That(capture.Count, Is.EqualTo(3));
            Assert.That(capture.First, Is.EqualTo(20)); Assert.That(capture.Last, Is.EqualTo(30));
            Assert.That(capture.Min, Is.EqualTo(20)); Assert.That(capture.Max, Is.EqualTo(40));
            Assert.That(capture.Seconds, Is.EqualTo(4)); Assert.That(capture.WeightedMilliseconds, Is.EqualTo(110));
        });
    }
}
