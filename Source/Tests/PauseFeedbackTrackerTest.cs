using Multiplayer.Common;

namespace Tests;

public class PauseFeedbackTrackerTest
{
    [Test] public void CatchUpStatusTracksEachBarrierUntilItsCommandIsApplied()
    {
        var tracker = new PauseFeedbackTracker();
        var first = Vote(10, 1, 6); first.pauseBarrierId = 41;
        var second = Vote(11, 1, 6); second.pauseBarrierId = 42;
        tracker.Received(first, 2, 0); tracker.Received(second, 2, 0);
        Assert.That(tracker.IsCatchingUpToBarrier(41), Is.True);
        Assert.That(tracker.IsCatchingUpToBarrier(42), Is.True);
        Assert.That(tracker.IsCatchingUpToBarrier(0), Is.False);
        tracker.Applied(first);
        Assert.That(tracker.IsCatchingUpToBarrier(41), Is.False);
        Assert.That(tracker.IsCatchingUpToBarrier(42), Is.True);
        tracker.Clear();
        Assert.That(tracker.IsCatchingUpToBarrier(42), Is.False);
    }
    [Test] public void DiscardsUnappliedPausesOnlyOnceTheClockHasPassedThem()
    {
        var tracker = new PauseFeedbackTracker();
        var cmd = Vote(10, 1, 6); cmd.pauseBarrierId = 41;
        tracker.Received(cmd, 2, 0);
        Assert.That(tracker.DiscardPassed(10), Is.Empty);
        Assert.That(tracker.ForView(6, true, 1), Is.EqualTo(PauseFeedbackTracker.Status.Received));
        Assert.That(tracker.DiscardPassed(11), Is.EqualTo(new[] { 41 }));
        Assert.That(tracker.IsCatchingUpToBarrier(41), Is.False);
        Assert.That(tracker.ForView(6, true, 1), Is.EqualTo(PauseFeedbackTracker.Status.None));
    }
    [Test] public void ProcessedPauseClearsAnUnconfirmedRequest()
    {
        var tracker = new PauseFeedbackTracker(); tracker.Request(6, 0);
        tracker.Applied(Vote(5, 1, 6));
        Assert.That(tracker.ForView(6, true, 1), Is.EqualTo(PauseFeedbackTracker.Status.None));
    }
    [Test] public void ProcessedGlobalPauseClearsAMapRequest()
    {
        var tracker = new PauseFeedbackTracker(); tracker.Request(6, 0);
        tracker.Applied(new ScheduledCommand(CommandType.PauseAll, 5, 0, -1, 1, Array.Empty<byte>()));
        Assert.That(tracker.ForView(6, true, 1), Is.EqualTo(PauseFeedbackTracker.Status.None));
    }
    private static ScheduledCommand Vote(int tick, int player, int target, TimeVote vote = TimeVote.Paused)
    {
        var data = new byte[5]; data[0] = (byte)vote; Array.Copy(BitConverter.GetBytes(target), 0, data, 1, 4);
        return new ScheduledCommand(CommandType.TimeSpeedVote, tick, -1, -1, player, data);
    }
    [Test] public void ShowsRequestThenReceivedAndClearsOnlyOnMatchingExecution()
    {
        var tracker = new PauseFeedbackTracker(); tracker.Request(6, 10);
        Assert.That(tracker.ForView(6, true, 11), Is.EqualTo(PauseFeedbackTracker.Status.Requested));
        var cmd = Vote(100, 3, 6); tracker.Received(cmd, 3, 10.2); tracker.Received(cmd, 3, 10.2);
        Assert.That(tracker.ForView(6, true, 12), Is.EqualTo(PauseFeedbackTracker.Status.Received));
        tracker.Applied(Vote(99, 3, 6));
        Assert.That(tracker.ForView(6, true, 12), Is.EqualTo(PauseFeedbackTracker.Status.Received));
        tracker.Applied(cmd);
        Assert.That(tracker.ForView(6, true, 12), Is.EqualTo(PauseFeedbackTracker.Status.None));
    }
    [Test] public void ReceivedRequestsAreVisibleOnlyForTheirMapUnlessGlobal()
    {
        var tracker = new PauseFeedbackTracker(); tracker.Received(Vote(20, 1, 6), 2, 0);
        Assert.That(tracker.ForView(1, true, 1), Is.EqualTo(PauseFeedbackTracker.Status.None));
        Assert.That(tracker.ForView(1, false, 1), Is.EqualTo(PauseFeedbackTracker.Status.Received));
        tracker.Clear(); tracker.Received(new ScheduledCommand(CommandType.PauseAll, 21, 0, -1, 1, Array.Empty<byte>()), 2, 0);
        Assert.That(tracker.ForView(1, true, 1), Is.EqualTo(PauseFeedbackTracker.Status.Received));
    }
    [Test] public void IgnoresNonPauseAndMalformedCommandsAndExpiresUnconfirmedLocalRequest()
    {
        var tracker = new PauseFeedbackTracker();
        tracker.Received(Vote(1, 2, 1, TimeVote.Normal), 2, 0);
        tracker.Received(new ScheduledCommand(CommandType.TimeSpeedVote, 2, 0, -1, 2, new byte[] { 0 }), 2, 0);
        Assert.That(tracker.ForView(1, true, 0), Is.EqualTo(PauseFeedbackTracker.Status.None));
        tracker.Request(1, 0); Assert.That(tracker.ForView(1, true, 14), Is.EqualTo(PauseFeedbackTracker.Status.Requested));
        Assert.That(tracker.ForView(1, true, 16), Is.EqualTo(PauseFeedbackTracker.Status.None));
    }
    [Test] public void SupportsDirectGlobalAndMapSpeedCommands()
    {
        var tracker = new PauseFeedbackTracker();
        var map = new ScheduledCommand(CommandType.MapTimeSpeed, 1, 0, 6, 2, new byte[] { 0 });
        tracker.Received(map, 2, 0); Assert.That(tracker.ForView(6, true, 1), Is.EqualTo(PauseFeedbackTracker.Status.Received));
        Assert.That(tracker.ForView(1, true, 1), Is.EqualTo(PauseFeedbackTracker.Status.None));
        tracker.Applied(map);
        var global = new ScheduledCommand(CommandType.GlobalTimeSpeed, 2, 0, -1, 2, new byte[] { 0 });
        tracker.Received(global, 2, 0); Assert.That(tracker.ForView(1, true, 1), Is.EqualTo(PauseFeedbackTracker.Status.Received));
        tracker.Applied(global); Assert.That(tracker.ForView(1, true, 1), Is.EqualTo(PauseFeedbackTracker.Status.None));
    }
    [Test] public void SuppressesFastPausesAndPreservesTheDelayAcrossServerAcknowledgement()
    {
        var tracker = new PauseFeedbackTracker(); var cmd = Vote(10, 4, 6);
        tracker.Request(6, 1); Assert.That(tracker.ForView(6, true, 1.49), Is.EqualTo(PauseFeedbackTracker.Status.None));
        tracker.Received(cmd, 4, 1.2); Assert.That(tracker.ForView(6, true, 1.49), Is.EqualTo(PauseFeedbackTracker.Status.None));
        tracker.Applied(cmd); Assert.That(tracker.ForView(6, true, 1.6), Is.EqualTo(PauseFeedbackTracker.Status.None));
        tracker.Request(6, 2); tracker.Received(cmd, 4, 2.3);
        Assert.That(tracker.ForView(6, true, 2.51), Is.EqualTo(PauseFeedbackTracker.Status.Received));
        tracker.Clear(); tracker.Received(cmd, 3, 3);
        Assert.That(tracker.ForView(6, true, 3.49), Is.EqualTo(PauseFeedbackTracker.Status.None));
        Assert.That(tracker.ForView(6, true, 3.51), Is.EqualTo(PauseFeedbackTracker.Status.Received));
    }
}
