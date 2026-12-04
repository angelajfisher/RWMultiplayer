using System;
using System.Diagnostics;
using System.Linq;
using Multiplayer.Common.Networking.Packet;

namespace Multiplayer.Common;

public sealed class PauseBarrierManager
{
    private readonly MultiplayerServer server;
    private readonly Func<double> clock;
    private readonly PauseBarrierQueue barriers = new();
    private string lastStatus = "";
    public PauseBarrierManager(MultiplayerServer server, Func<double>? clock = null)
    {
        this.server = server;
        this.clock = clock ?? (() => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency);
    }
    public bool CanAdvance(int tick) => barriers.CanAdvance(tick);
    public bool NeedsBoundaryAdvance(int tick) => barriers.Current?.Tick == tick;

    public int Register(ScheduledCommand cmd)
    {
        if (server.IsStandaloneServer || !IsPause(cmd)) return 0;
        int id = barriers.Add(cmd.ticks, server.PlayingIngamePlayers.Select(p => p.id), clock());
        if (id != 0) Publish();
        return id;
    }

    public static bool IsPause(ScheduledCommand cmd)
    {
        if (cmd.type == CommandType.PauseAll) return true;
        if (cmd.data == null || cmd.data.Length == 0) return false;
        return cmd.type switch
        {
            CommandType.TimeSpeedVote => cmd.data.Length >= 5 && (cmd.data[0] == (byte)TimeVote.Paused || cmd.data[0] == (byte)TimeVote.ResetGlobal),
            CommandType.GlobalTimeSpeed or CommandType.MapTimeSpeed => cmd.data[0] == (byte)TimeVote.Paused,
            _ => false
        };
    }

    public void Handle(ServerPlayer player, int id, bool release)
    {
        bool changed = release
            ? player.IsHost && barriers.Current is { } current && clock() - current.Started >= 5 && barriers.Release(id)
            : barriers.Acknowledge(id, player.id);
        if (changed) Publish();
    }

    public void Tick()
    {
        if (barriers.Current == null) return;
        var connected = server.PlayingIngamePlayers.Select(p => p.id).ToHashSet();
        foreach (int id in barriers.Current.Pending.ToArray())
            if (!connected.Contains(id)) barriers.RemovePlayer(id);
        Publish();
    }

    private void Publish()
    {
        var current = barriers.Current;
        bool warning = current != null && clock() - current.Started >= 5;
        string waiting = current == null ? "" : string.Join(", ", server.PlayingIngamePlayers.Where(p => current.Pending.Contains(p.id)).Select(p => p.Username));
        string status = $"{current?.Id ?? 0}:{warning}:{waiting}";
        if (status == lastStatus) return;
        lastStatus = status;
        server.SendToPlaying(new ServerPauseBarrierPacket(current?.Id ?? 0, warning, waiting));
    }
}
