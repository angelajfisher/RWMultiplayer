using System.Collections.Generic;
using System.Linq;

namespace Multiplayer.Common;

// Server-thread-only, transient coordination; it never advances a simulation.
public sealed class PauseBarrierQueue
{
    public sealed class Barrier(int id, int tick, IEnumerable<int> participants, double started)
    {
        public readonly int Id = id;
        public readonly int Tick = tick;
        public readonly HashSet<int> Pending = new(participants);
        public readonly double Started = started;
    }
    private readonly List<Barrier> barriers = new();
    private int nextId;
    public Barrier? Current => barriers.Count == 0 ? null : barriers[0];
    public int Add(int tick, IEnumerable<int> participants, double now)
    {
        var barrier = new Barrier(++nextId, tick, participants, now);
        if (barrier.Pending.Count == 0) return 0;
        barriers.Add(barrier);
        return barrier.Id;
    }
    public bool Acknowledge(int id, int player)
    {
        var barrier = barriers.FirstOrDefault(b => b.Id == id);
        if (barrier == null || !barrier.Pending.Remove(player)) return false;
        Trim(); return true;
    }
    public bool RemovePlayer(int player)
    {
        bool changed = false;
        foreach (var barrier in barriers) changed |= barrier.Pending.Remove(player);
        Trim(); return changed;
    }
    public bool Release(int id)
    {
        if (Current?.Id != id) return false;
        barriers.RemoveAt(0); Trim(); return true;
    }
    private void Trim() { while (Current is { Pending.Count: 0 }) barriers.RemoveAt(0); }
    // Commands scheduled at T run when the client reaches T; clients require
    // tickUntil > T, so publish T+1 before stopping the server clock.
    public bool CanAdvance(int gameTimer) => Current == null || gameTimer <= Current.Tick;
}
