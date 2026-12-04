using Multiplayer.Common;
using Multiplayer.Common.Networking.Packet;

namespace Tests;

[NonParallelizable]
public class PauseBarrierIntegrationTest
{
    private sealed class CaptureConnection(string name) : ConnectionBase
    {
        public readonly List<(Packets id, byte[] data)> sent = new();
        public override int Latency { get; set; }
        protected override void SendRaw(byte[] raw, bool reliable) => sent.Add(((Packets)(raw[0] & 0x3f), raw[1..]));
        protected override void OnClose(ServerDisconnectPacket? goodbye) { }
        public CaptureConnection Init() { username = name; return this; }
    }

    [Test]
    public void ServerWaitsForAppliedAcksWarnsAndOnlyHostCanRelease()
    {
        var server = MultiplayerServer.instance = new MultiplayerServer(new ServerSettings { timeControl = TimeControl.LowestWins });
        try
        {
            double now = 0; server.pauseBarriers = new PauseBarrierManager(server, () => now);
            server.hostUsername = "host";
            ServerPlayer Add(int id, string name)
            {
                var conn = new CaptureConnection(name).Init();
                var player = new ServerPlayer(id, conn) { status = PlayerStatus.Playing };
                conn.serverPlayer = player; conn.ChangeState(ConnectionStateEnum.ServerPlaying);
                server.playerManager.Players.Add(player); return player;
            }
            var host = Add(1, "host"); var guest = Add(2, "guest");
            server.gameTimer = 20;
            server.commands.Send(CommandType.TimeSpeedVote, 0, -1, ByteWriter.GetBytes(TimeVote.Paused, -1), host);
            var connection = (CaptureConnection)host.conn;
            var cmdBytes = connection.sent.Last(x => x.id == Packets.Server_Command).data;
            var packet = BinderOf.Identity<ServerCommandPacket>().Deserialize(cmdBytes);
            Assert.That(packet.pauseBarrierId, Is.GreaterThan(0));
            Assert.That(server.pauseBarriers.CanAdvance(20), Is.True);
            Assert.That(server.pauseBarriers.CanAdvance(21), Is.False);
            server.pauseBarriers.Handle(guest, packet.pauseBarrierId, true);
            Assert.That(server.pauseBarriers.CanAdvance(21), Is.False, "guest cannot release");
            server.pauseBarriers.Handle(host, packet.pauseBarrierId, true);
            Assert.That(server.pauseBarriers.CanAdvance(21), Is.False, "host cannot release before the warning threshold");
            server.pauseBarriers.Handle(host, packet.pauseBarrierId, false);
            now = 5.1; server.pauseBarriers.Tick();
            var statusBytes = connection.sent.Last(x => x.id == Packets.Server_PauseBarrier).data;
            var status = BinderOf.Identity<ServerPauseBarrierPacket>().Deserialize(statusBytes);
            Assert.That(status.warning, Is.True); Assert.That(status.waiting, Is.EqualTo("guest"));
            server.pauseBarriers.Handle(host, packet.pauseBarrierId, true);
            Assert.That(server.pauseBarriers.CanAdvance(21), Is.True);
            statusBytes = connection.sent.Last(x => x.id == Packets.Server_PauseBarrier).data;
            Assert.That(BinderOf.Identity<ServerPauseBarrierPacket>().Deserialize(statusBytes).id, Is.Zero);
        }
        finally { MultiplayerServer.instance = null; }
    }

    [Test]
    public void DedicatedServerDoesNotStartBarrierWithoutAnAdminRecoveryPath()
    {
        var server = MultiplayerServer.instance = new MultiplayerServer(new ServerSettings()) { IsStandaloneServer = true };
        try
        {
            var command = new ScheduledCommand(CommandType.PauseAll, 30, 0, -1, 1, Array.Empty<byte>());
            Assert.That(server.pauseBarriers.Register(command), Is.Zero);
            Assert.That(server.pauseBarriers.CanAdvance(31), Is.True);
        }
        finally { MultiplayerServer.instance = null; }
    }

    [Test]
    public void ServerLoopPublishesExactlyOneBoundaryStepThenResumesAfterAcks()
    {
        var server = MultiplayerServer.instance = new MultiplayerServer(new ServerSettings { timeControl = TimeControl.LowestWins, direct = false, lan = false });
        server.hostUsername = "host"; server.gameTimer = 50;
        ServerPlayer Add(int id, string name)
        {
            var conn = new CaptureConnection(name).Init();
            var player = new ServerPlayer(id, conn) { status = PlayerStatus.Playing, ticksBehindReceivedAt = 50 };
            conn.serverPlayer = player; conn.ChangeState(ConnectionStateEnum.ServerPlaying);
            server.playerManager.Players.Add(player); return player;
        }
        var host = Add(1, "host"); var guest = Add(2, "guest");
        server.commands.Send(CommandType.TimeSpeedVote, 0, -1, ByteWriter.GetBytes(TimeVote.Paused, -1), host);
        var command = ((CaptureConnection)host.conn).sent.Last(x => x.id == Packets.Server_Command).data;
        int barrierId = BinderOf.Identity<ServerCommandPacket>().Deserialize(command).pauseBarrierId;
        server.running = true;
        var thread = new Thread(server.Run) { IsBackground = true }; thread.Start();
        try
        {
            Assert.That(SpinWait.SpinUntil(() => server.gameTimer >= 51, TimeSpan.FromSeconds(3)), Is.True, "pause boundary must be published");
            Thread.Sleep(150);
            Assert.That(server.gameTimer, Is.EqualTo(51), "server holds at the command boundary");
            server.Enqueue(() => { server.pauseBarriers.Handle(host, barrierId, false); server.pauseBarriers.Handle(guest, barrierId, false); });
            Assert.That(SpinWait.SpinUntil(() => server.gameTimer > 51, TimeSpan.FromSeconds(3)), Is.True, "server advances once every participant acknowledged");
        }
        finally
        {
            server.running = false; thread.Join(TimeSpan.FromSeconds(3)); MultiplayerServer.instance = null;
        }
    }
}
