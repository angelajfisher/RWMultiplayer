using Multiplayer.Common;

namespace Tests;

public class PauseBarrierQueueTest
{
    [Test] public void PublishesBoundaryAndWaitsForEveryParticipant()
    {
        var queue = new PauseBarrierQueue();
        int id = queue.Add(100, new[] { 1, 2 }, 0);
        Assert.That(queue.CanAdvance(100), Is.True);
        Assert.That(queue.CanAdvance(101), Is.False);
        Assert.That(queue.Acknowledge(id, 1), Is.True);
        Assert.That(queue.CanAdvance(101), Is.False);
        Assert.That(queue.Acknowledge(id, 1), Is.False);
        Assert.That(queue.Acknowledge(id, 2), Is.True);
        Assert.That(queue.CanAdvance(101), Is.True);
    }
    [Test] public void QueuedBarriersAcceptEarlyAcksAndReleaseInOrder()
    {
        var queue = new PauseBarrierQueue();
        int first = queue.Add(10, new[] { 1, 2 }, 0);
        int next = queue.Add(11, new[] { 1, 2 }, 1);
        Assert.That(queue.Acknowledge(next, 1), Is.True);
        Assert.That(queue.Release(next), Is.False);
        Assert.That(queue.Release(first), Is.True);
        Assert.That(queue.CanAdvance(11), Is.True);
        Assert.That(queue.CanAdvance(12), Is.False);
        Assert.That(queue.Acknowledge(first, 2), Is.False);
        Assert.That(queue.Acknowledge(next, 2), Is.True);
        Assert.That(queue.Current, Is.Null);
    }
    [Test] public void DisconnectRemovesPlayerFromEveryBarrier()
    {
        var queue = new PauseBarrierQueue();
        int first = queue.Add(10, new[] { 1, 2 }, 0);
        queue.Add(11, new[] { 2 }, 1);
        queue.RemovePlayer(2);
        Assert.That(queue.Acknowledge(first, 1), Is.True);
        Assert.That(queue.Current, Is.Null);
        Assert.That(queue.Add(12, Array.Empty<int>(), 2), Is.EqualTo(0));
    }
    [Test] public void PauseRecognitionRejectsNonPausesAndMalformedVotes()
    {
        ScheduledCommand Cmd(CommandType type, byte[] data) => new(type, 0, 0, -1, 1, data);
        Assert.That(PauseBarrierManager.IsPause(Cmd(CommandType.TimeSpeedVote, new byte[] { (byte)TimeVote.Paused })), Is.False);
        Assert.That(PauseBarrierManager.IsPause(Cmd(CommandType.TimeSpeedVote, new byte[] { (byte)TimeVote.Paused, 0, 0, 0, 0 })), Is.True);
        Assert.That(PauseBarrierManager.IsPause(Cmd(CommandType.TimeSpeedVote, new byte[] { (byte)TimeVote.ResetGlobal, 0, 0, 0, 0 })), Is.True);
        Assert.That(PauseBarrierManager.IsPause(Cmd(CommandType.TimeSpeedVote, new byte[] { (byte)TimeVote.Normal, 0, 0, 0, 0 })), Is.False);
        Assert.That(PauseBarrierManager.IsPause(Cmd(CommandType.PauseAll, Array.Empty<byte>())), Is.True);
        Assert.That(PauseBarrierManager.IsPause(Cmd(CommandType.MapTimeSpeed, new byte[] { (byte)TimeVote.Paused })), Is.True);
        Assert.That(PauseBarrierManager.IsPause(Cmd(CommandType.Sync, new byte[] { 0 })), Is.False);
    }
    [Test] public void BarrierIdIsTransportOnlyAndDoesNotChangeSavedCommands()
    {
        var cmd = new ScheduledCommand(CommandType.PauseAll, 12, 1, -1, 2, Array.Empty<byte>()) { pauseBarrierId = 42 };
        var saved = ScheduledCommand.Deserialize(new ByteReader(ScheduledCommand.Serialize(cmd)));
        Assert.That(saved.pauseBarrierId, Is.Zero);
        var packet = Multiplayer.Common.Networking.Packet.ServerCommandPacket.From(cmd);
        Assert.That(packet.ToCommand().pauseBarrierId, Is.EqualTo(42));
    }
}
