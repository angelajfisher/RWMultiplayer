using System;
using System.Collections.Generic;

namespace Multiplayer.Common;

// Transient, client-local UI information only; never changes simulation state.
public sealed class PauseFeedbackTracker
{
    public enum Status { None, Requested, Received }
    private const int MaxPending = 64;
    public const int AllMaps = int.MinValue;
    private readonly List<(CommandType type, int tick, int player, int target, double since)> pending = new();
    private readonly Dictionary<int, int> pendingBarriers = new(); // id -> scheduled tick
    public const double DisplayDelaySeconds = 0.5;
    private int requestedTarget;
    private bool requested;
    private double requestTime;

    public void Clear() { pending.Clear(); pendingBarriers.Clear(); requested = false; }
    public void Request(int target, double now) { requested = true; requestedTarget = target; requestTime = now; }
    public static bool TryGetTarget(ScheduledCommand command, out int target)
    {
        target = 0;
        if (command == null) return false;
        if (command.type == CommandType.PauseAll) { target = AllMaps; return true; }
        if (command.data == null || command.data.Length == 0 || command.data[0] != (byte)TimeVote.Paused) return false;
        if (command.type == CommandType.GlobalTimeSpeed) { target = AllMaps; return true; }
        if (command.type == CommandType.MapTimeSpeed) { target = command.mapId; return true; }
        if (command.type != CommandType.TimeSpeedVote || command.data.Length < 5) return false;
        target = BitConverter.ToInt32(command.data, 1);
        return true;
    }
    public void Received(ScheduledCommand command, int localPlayer, double now)
    {
        if (command != null && command.pauseBarrierId != 0) pendingBarriers[command.pauseBarrierId] = command.ticks;
        if (!TryGetTarget(command, out int target)) return;
        double since = now;
        if (requested && command.playerId == localPlayer && target == requestedTarget) { since = requestTime; requested = false; }
        if (pending.Exists(p => p.type == command.type && p.tick == command.ticks && p.player == command.playerId && p.target == target)) return;
        if (pending.Count >= MaxPending) pending.RemoveAt(0);
        pending.Add((command.type, command.ticks, command.playerId, target, since));
    }
    public void Applied(ScheduledCommand command)
    {
        if (command != null && command.pauseBarrierId != 0) pendingBarriers.Remove(command.pauseBarrierId);
        if (!TryGetTarget(command, out int target)) return;
        // Any processed pause covering the requested view answers an unconfirmed local request.
        if (requested && (target == AllMaps || target == requestedTarget)) requested = false;
        pending.RemoveAll(p => p.type == command.type && p.tick == command.ticks && p.player == command.playerId && p.target == target);
    }
    public bool IsCatchingUpToBarrier(int barrierId) => barrierId != 0 && pendingBarriers.ContainsKey(barrierId);

    // A command only runs while the clock is at its tick. Once the clock has passed it, the entry was
    // either applied or lost, so drop it. Returns lost barriers, which the server may still be waiting on.
    public List<int> DiscardPassed(int timer)
    {
        pending.RemoveAll(p => p.tick < timer);
        var passed = new List<int>();
        foreach (var barrier in pendingBarriers)
            if (barrier.Value < timer) passed.Add(barrier.Key);
        foreach (int id in passed) pendingBarriers.Remove(id);
        return passed;
    }
    public Status ForView(int target, bool asyncTime, double now)
    {
        for (int i = 0; i < pending.Count; i++)
            if (now - pending[i].since >= DisplayDelaySeconds && Visible(pending[i].target, target, asyncTime)) return Status.Received;
        if (requested && now - requestTime > 15) requested = false;
        return requested && now - requestTime >= DisplayDelaySeconds && Visible(requestedTarget, target, asyncTime) ? Status.Requested : Status.None;
    }
    private static bool Visible(int commandTarget, int viewTarget, bool asyncTime) =>
        commandTarget == AllMaps || !asyncTime || commandTarget == viewTarget;
}
