using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;
using MP = Multiplayer.Client.Multiplayer;

namespace IdeologyFactionFix;

public sealed class FollowerIndexEntry : IExposable
{
    public Ideo ideology;
    public Faction faction;
    public int count;
    public void ExposeData()
    {
        Scribe_References.Look(ref ideology, "ideology");
        Scribe_References.Look(ref faction, "faction");
        Scribe_Values.Look(ref count, "count");
    }
}

// This is simulation state, not a local performance cache: it is serialized
// into saves and join points, and only rebuilt by deterministic game work.
public sealed class FollowerIndex : GameComponent
{
    private const int ReconciliationInterval = 2500;
    private List<FollowerIndexEntry> entries = new();
    private readonly Dictionary<(Ideo, Faction), int> counts = new();
    private bool initialized;
    private bool dirty = true;
    private int lastReconciliation = -1;
    [ThreadStatic] private static int mutationDepth;
    public FollowerIndex(Game game) { }
    public static FollowerIndex Current => Verse.Current.Game?.GetComponent<FollowerIndex>();
    private static bool InSimulation => MP.Ticking || MP.ExecutingCmds;

    public static bool BeginMutation()
    {
        if (!ColonyScope.Enabled || !InSimulation || RoleLoadGuard.Rebuilding) return false;
        mutationDepth++;
        RenderFollowerCounts.Invalidate();
        if (Current is { } index) index.dirty = true;
        return true;
    }
    public static void EndMutation(bool active)
    {
        if (!active) return;
        RenderFollowerCounts.Invalidate();
        if (Current is { } index) index.dirty = true;
        if (mutationDepth > 0) mutationDepth--;
    }
    public bool TryCount(Ideo ideology, Faction faction, out int count)
    {
        count = 0;
        if (RoleLoadGuard.Rebuilding || mutationDepth != 0) return false;
        if (!initialized || dirty)
        {
            // Local UI reads must never change shared state or pick the time
            // of a rebuild. They use a fresh scan until simulation catches up.
            if (!InSimulation) return false;
            Rebuild();
        }
        return counts.TryGetValue((ideology, faction), out count) || initialized;
    }
    private void Rebuild()
    {
        var next = new Dictionary<(Ideo, Faction), int>();
        var pawns = PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive;
        for (int i = 0; i < pawns.Count; i++)
        {
            var p = pawns[i]; var faction = p.Faction; var ideology = p.Ideo;
            if (ideology == null || !ColonyScope.IsColony(faction) || !p.RaceProps.Humanlike || p.HostFaction != null || p.InCryptosleep || p.IsSlave || p.IsQuestLodger()) continue;
            var key = (ideology, faction);
            next.TryGetValue(key, out int value); next[key] = value + 1;
        }
        counts.Clear(); entries.Clear();
        foreach (var pair in next.OrderBy(p => p.Key.Item2.loadID).ThenBy(p => p.Key.Item1.id))
        {
            counts.Add(pair.Key, pair.Value);
            entries.Add(new FollowerIndexEntry { ideology = pair.Key.Item1, faction = pair.Key.Item2, count = pair.Value });
        }
        initialized = true; dirty = false;
    }
    public override void GameComponentTick()
    {
        if (!ColonyScope.Enabled || !InSimulation || RoleLoadGuard.Rebuilding || Find.TickManager == null || mutationDepth != 0) return;
        int now = Find.TickManager.TicksGame;
        if (lastReconciliation < 0 || now < lastReconciliation || (long)now - lastReconciliation >= ReconciliationInterval)
        {
            Rebuild(); lastReconciliation = now;
        }
        else if (!initialized || dirty) Rebuild();
    }
    public override void ExposeData()
    {
        Scribe_Values.Look(ref initialized, "followerIndexInitialized", false);
        Scribe_Values.Look(ref dirty, "followerIndexDirty", true);
        Scribe_Values.Look(ref lastReconciliation, "followerIndexLastReconciliation", -1);
        Scribe_Collections.Look(ref entries, "followerIndexEntries", LookMode.Deep);
        entries ??= new();
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            counts.Clear();
            foreach (var entry in entries)
                if (entry?.ideology != null && entry.faction != null) counts[(entry.ideology, entry.faction)] = entry.count;
                else dirty = true;
        }
    }
}

[HarmonyPatch]
static class FollowerIndexMutations
{
    static IEnumerable<MethodBase> TargetMethods()
    {
        foreach (var item in new (Type type, string name)[] {
            (typeof(Pawn_IdeoTracker), nameof(Pawn_IdeoTracker.SetIdeo)),
            (typeof(Pawn_GuestTracker), nameof(Pawn_GuestTracker.SetGuestStatus)),
            (typeof(Pawn), nameof(Pawn.SetFaction)), (typeof(Pawn), nameof(Pawn.Kill)),
            (typeof(Pawn), nameof(Pawn.SpawnSetup)), (typeof(Pawn), nameof(Pawn.DeSpawn)),
            (typeof(Pawn), nameof(Pawn.Destroy)),
            (typeof(MapPawns), nameof(MapPawns.RegisterPawn)), (typeof(MapPawns), nameof(MapPawns.DeRegisterPawn)),
            (typeof(Caravan), nameof(Caravan.AddPawn)), (typeof(Caravan), nameof(Caravan.RemovePawn)),
            (typeof(TravellingTransporters), nameof(TravellingTransporters.AddTransporter)),
            (typeof(Game), nameof(Game.AddMap)), (typeof(Game), nameof(Game.DeinitAndRemoveMap)),
            (typeof(Building_CryptosleepCasket), nameof(Building_CryptosleepCasket.TryAcceptThing)),
            (typeof(Building_CryptosleepCasket), nameof(Building_CryptosleepCasket.EjectContents))
        })
        {
            var method = AccessTools.DeclaredMethod(item.type, item.name);
            if (method == null) throw new MissingMethodException(item.type.FullName, item.name);
            yield return method;
        }
    }
    static void Prefix(out bool __state) => __state = FollowerIndex.BeginMutation();
    static Exception Finalizer(Exception __exception, bool __state) { FollowerIndex.EndMutation(__state); return __exception; }
}

// Only these world objects participate in PawnsFinder's caravan/transport list.
[HarmonyPatch]
static class FollowerIndexWorldObjects
{
    static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.DeclaredMethod(typeof(WorldObjectsHolder), nameof(WorldObjectsHolder.Add));
        yield return AccessTools.DeclaredMethod(typeof(WorldObjectsHolder), nameof(WorldObjectsHolder.Remove));
    }
    static void Prefix(WorldObject __0, out bool __state) =>
        __state = (__0 is Caravan || __0 is TravellingTransporters) && FollowerIndex.BeginMutation();
    static Exception Finalizer(Exception __exception, bool __state) { FollowerIndex.EndMutation(__state); return __exception; }
}
