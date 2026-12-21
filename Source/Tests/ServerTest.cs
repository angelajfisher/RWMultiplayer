using System.Diagnostics;
using LiteNetLib;
using Multiplayer.Common;

namespace Tests;

[NonParallelizable]
public class ServerTest
{
    private List<Action> teardownActions = new();

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        ServerLog.detailEnabled = true;
        ServerLog.verboseEnabled = true;
        ServerLog.error = Assert.Fail;
    }

    [TearDown]
    public void TearDown()
    {
        foreach (var action in teardownActions)
            action();
        teardownActions.Clear();
    }

    [Test]
    public void Test()
    {
        var server = MakeServer(out var port);
        ConnectClient(port, typeof(TestJoiningState));

        var timeoutWatch = Stopwatch.StartNew();
        while (true)
        {
            if (server.InitDataState == InitDataState.Complete && server.playerManager.Players.Count == 0)
                break; // Success

            if (timeoutWatch.ElapsedMilliseconds > 2000)
                Assert.Fail("Timeout");

            Thread.Sleep(50);
        }
    }

    [Test]
    public void LocalWorldUploadCompletesJoinPointOnServerQueueAndRejectsStaleWork()
    {
        var prior = MultiplayerServer.instance;
        try
        {
            var server = MultiplayerServer.instance = new MultiplayerServer(new ServerSettings { direct = false, lan = false });
            server.hostUsername = "Host";
            var conn = new RecordingConnection("Host");
            conn.serverPlayer = new ServerPlayer(0, conn);
            conn.ChangeState(ConnectionStateEnum.ServerPlaying);
            Assert.That(server.worldData.TryStartJoinPointCreation(true), Is.True);
            var writer = new ByteWriter();
            writer.WriteInt32(1);
            writer.WriteInt32(7);
            writer.WritePrefixedBytes(new byte[] { 1, 2, 3 });
            writer.WritePrefixedBytes(new byte[] { 4, 5 });
            writer.WritePrefixedBytes(new byte[] { 6 });
            var data = writer.ToArray();

            var generation = server.worldData.JoinPointGeneration;
            LocalWorldUpload.Enqueue(server, conn, data, generation);
            Assert.That(server.worldData.CreatingJoinPoint, Is.True, "enqueue does not run on the caller thread");
            server.queue.RunQueue(Assert.Fail);
            Assert.That(server.worldData.CreatingJoinPoint, Is.False);
            Assert.That(server.worldData.mapData[7], Is.EqualTo(new byte[] { 1, 2, 3 }));
            Assert.That(server.worldData.savedGame, Is.EqualTo(new byte[] { 4, 5 }));
            Assert.That(server.worldData.sessionData, Is.EqualTo(new byte[] { 6 }));

            LocalWorldUpload.Enqueue(server, conn, data, generation);
            server.worldData.savedGame = new byte[] { 9 };
            server.queue.RunQueue(Assert.Fail);
            Assert.That(server.worldData.savedGame, Is.EqualTo(new byte[] { 9 }), "no active join point means stale work is ignored");
            Assert.That(server.worldData.TryStartJoinPointCreation(true), Is.True);
            LocalWorldUpload.Enqueue(server, conn, data, generation);
            server.queue.RunQueue(Assert.Fail);
            Assert.That(server.worldData.CreatingJoinPoint, Is.True, "a snapshot from the previous request cannot complete a new one");
            Assert.That(server.worldData.savedGame, Is.EqualTo(new byte[] { 9 }));
            server.worldData.AbortJoinPointCreation();
        }
        finally { MultiplayerServer.instance = prior; }
    }

    // The host's startup upload is a complete snapshot taken at that tick. A joiner that connects before the
    // host has ticked (e.g. the host has not unpaused after loading) must be served that snapshot instead of
    // triggering a second save/reload/upload.
    [Test]
    public void StartupWorldUploadSatisfiesTheJoinPointCooldown()
    {
        var prior = MultiplayerServer.instance;
        try
        {
            var server = MultiplayerServer.instance = new MultiplayerServer(new ServerSettings { direct = false, lan = false });
            server.hostUsername = "Host";
            var conn = new RecordingConnection("Host");
            conn.serverPlayer = new ServerPlayer(0, conn);
            conn.ChangeState(ConnectionStateEnum.ServerPlaying);
            var state = (ServerPlayingState)conn.StateObj!;

            var writer = new ByteWriter();
            writer.WriteInt32(1);
            writer.WriteInt32(7);
            writer.WritePrefixedBytes(new byte[] { 1, 2, 3 });
            writer.WritePrefixedBytes(new byte[] { 4, 5 });
            writer.WritePrefixedBytes(new byte[] { 6 });

            Assert.That(server.worldData.lastJoinPointAtTick, Is.EqualTo(-1));
            Assert.That(server.worldData.CreatingJoinPoint, Is.False);

            // Startup upload: no join point is in progress.
            server.workTicks = 0;
            state.HandleWorldDataUpload(new ByteReader(writer.ToArray()));
            Assert.That(server.worldData.savedGame, Is.EqualTo(new byte[] { 4, 5 }));

            Assert.That(server.worldData.TryStartJoinPointCreation(), Is.False,
                "a joiner arriving before the host has ticked must reuse the startup snapshot");
            Assert.That(server.worldData.CreatingJoinPoint, Is.False);

            // Still within the cooldown after a few ticks of real work.
            server.workTicks = 29;
            Assert.That(server.worldData.TryStartJoinPointCreation(), Is.False);

            // A forced request (desync, explicit save, /joinpoint) always creates one.
            Assert.That(server.worldData.TryStartJoinPointCreation(true), Is.True);
            server.worldData.AbortJoinPointCreation();
        }
        finally { MultiplayerServer.instance = prior; }
    }

    [Test]
    public void JoinPointIsCreatedOnceTheHostHasTickedPastTheCooldown()
    {
        var prior = MultiplayerServer.instance;
        try
        {
            var server = MultiplayerServer.instance = new MultiplayerServer(new ServerSettings { direct = false, lan = false });
            server.hostUsername = "Host";
            var conn = new RecordingConnection("Host");
            conn.serverPlayer = new ServerPlayer(0, conn);
            conn.ChangeState(ConnectionStateEnum.ServerPlaying);
            var state = (ServerPlayingState)conn.StateObj!;

            var writer = new ByteWriter();
            writer.WriteInt32(0);
            writer.WritePrefixedBytes(new byte[] { 4, 5 });
            writer.WritePrefixedBytes(new byte[] { 6 });

            server.workTicks = 0;
            state.HandleWorldDataUpload(new ByteReader(writer.ToArray()));

            server.workTicks = 30;
            Assert.That(server.worldData.TryStartJoinPointCreation(), Is.True,
                "once the host has ticked, the startup snapshot is too old to hand to a joiner as is");
            server.worldData.AbortJoinPointCreation();
        }
        finally { MultiplayerServer.instance = prior; }
    }

    [Test]
    public async Task JoinPointAbortUnblocksWaiters()
    {
        var server = new MultiplayerServer(new ServerSettings
        {
            gameName = "Test",
            direct = false,
            lan = false
        });

        Assert.That(server.worldData.TryStartJoinPointCreation(true), Is.True);
        Assert.That(server.worldData.CreatingJoinPoint, Is.True);

        var waitTask = server.worldData.WaitJoinPoint();
        Assert.That(waitTask.IsCompleted, Is.False);

        server.worldData.AbortJoinPointCreation();

        var completed = await waitTask.WaitAsync(TimeSpan.FromSeconds(1));

        Assert.That(completed, Is.SameAs(server.worldData));
        Assert.That(server.worldData.CreatingJoinPoint, Is.False);
        Assert.That(server.worldData.WaitJoinPoint().IsCompleted, Is.True);
    }

    [Test]
    public void LoadingStateHandlesKeepAliveWhileWaitingForJoinPoint()
    {
        var server = MakeServer(out var port);
        Assert.That(server.worldData.TryStartJoinPointCreation(true), Is.True);

        _ = Task.Run(async () =>
        {
            await Task.Delay(200);
            server.worldData.EndJoinPointCreation();
        });

        ConnectClient(port, typeof(TestLoadingKeepAliveState));

        var timeoutWatch = Stopwatch.StartNew();
        while (true)
        {
            if (server.playerManager.Players.Count == 0)
                break;

            if (timeoutWatch.ElapsedMilliseconds > 2000)
                Assert.Fail("Timeout");

            Thread.Sleep(50);
        }
    }

    [Test]
    public void StandaloneJoinWithExistingPlayer_DoesNotStartJoinPoint()
    {
        var server = MakeServer(out var port);
        server.IsStandaloneServer = true;

        var existingConn = new RecordingConnection("existing");
        existingConn.ChangeState(ConnectionStateEnum.ServerPlaying);
        var existingPlayer = new ServerPlayer(100, existingConn);
        existingConn.serverPlayer = existingPlayer;
        server.playerManager.Players.Add(existingPlayer);

        ConnectClient(port, typeof(TestJoiningState));

        var timeoutWatch = Stopwatch.StartNew();
        while (true)
        {
            if (server.playerManager.Players.Count == 1)
                break;

            if (timeoutWatch.ElapsedMilliseconds > 2000)
                Assert.Fail("Timeout");

            Thread.Sleep(50);
        }

        Assert.That(server.worldData.CreatingJoinPoint, Is.False);
    }

    private void ConnectClient(int port, Type joiningStateType)
    {
        var clientListener = new TestNetListener(joiningStateType);
        var client = new NetManager(clientListener);
        client.Start();
        var peer = client.Connect("127.0.0.1", port, "");

        teardownActions.Add(() => client.Stop());

        Console.WriteLine($"Connected to {peer}");

        new Thread(() =>
        {
            while (client.IsRunning)
            {
                client.PollEvents();
                Thread.Sleep(50);
            }
        }) { IsBackground = true }.Start();
    }

    private MultiplayerServer MakeServer(out int port)
    {
        var server = MultiplayerServer.instance = new MultiplayerServer(new ServerSettings
        {
            gameName = "Test",
            direct = true,
            directAddress = "127.0.0.1:0", // 0 makes the OS choose any free port
            lan = false,
            autoJoinPoint = 0 // Disable: test server has no game simulation to complete join points
        })
        {
            running = true
        };

        server.worldData.savedGame = Array.Empty<byte>();

        var badEndpoint = server.settings.TryParseEndpoints(out var endpoints);
        Assert.That(badEndpoint, Is.Null);
        var success = LiteNetManager.Create(server, endpoints, out var liteNet);
        Assert.That(success, Is.True);
        server.netManagers.Add(liteNet);

        port = liteNet.netManagers[0].manager.LocalPort;

        var serverThread = new Thread(server.Run) { IsBackground = true };
        // Register the loop thread so TryStop's join contract is exercised here too.
        server.serverThread = serverThread;
        serverThread.Start();

        teardownActions.Add(() =>
        {
            server.running = false;
            serverThread.Join(timeout: TimeSpan.FromSeconds(2));
        });

        return server;
    }
}
