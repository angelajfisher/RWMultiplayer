using System;
using System.Collections.Generic;
using System.Reflection;
using IdeologyFactionFix;
using RimWorld;
using Verse;

namespace HarmonyLib
{
    [AttributeUsage(AttributeTargets.Class)] public class HarmonyPatch : Attribute { }
    public static class AccessTools { public static MethodInfo DeclaredMethod(Type t, string n) => t.GetMethod(n); }
}
namespace Multiplayer.Client { public static class Multiplayer { public static bool Ticking, ExecutingCmds; } }
namespace RimWorld
{
    public class Ideo { public int id; }
    public class Faction { public int loadID; public bool colony = true; }
    public class Pawn_IdeoTracker { public void SetIdeo() {} }
    public class Pawn_GuestTracker { public void SetGuestStatus() {} }
    public class Building_CryptosleepCasket { public void TryAcceptThing() {} public void EjectContents() {} }
    public static class PawnsFinder { public static int reads; public static List<Pawn> pawns = new(); public static List<Pawn> AllMapsCaravansAndTravellingTransporters_Alive { get { reads++; return pawns; } } }
}
namespace RimWorld.Planet { public class WorldObject {} public class Caravan : WorldObject { public void AddPawn() {} public void RemovePawn() {} } public class TravellingTransporters : WorldObject { public void AddTransporter() {} } public class WorldObjectsHolder { public void Add() {} public void Remove() {} } }
namespace Verse
{
    public interface IExposable { void ExposeData(); }
    public enum LoadSaveMode { Inactive, Saving, LoadingVars, ResolvingCrossRefs, PostLoadInit }
    public enum LookMode { Deep }
    public static class Scribe { public static LoadSaveMode mode; public static Dictionary<string, object> data = new(); }
    public static class Scribe_Values
    {
        public static void Look(ref bool value, string key, bool fallback = false) { if (Scribe.mode == LoadSaveMode.Saving) Scribe.data[key] = value; else if (Scribe.mode == LoadSaveMode.LoadingVars) value = Scribe.data.TryGetValue(key,out var o) ? (bool)o : fallback; }
        public static void Look(ref int value, string key, int fallback = 0) { if (Scribe.mode == LoadSaveMode.Saving) Scribe.data[key] = value; else if (Scribe.mode == LoadSaveMode.LoadingVars) value = Scribe.data.TryGetValue(key,out var o) ? (int)o : fallback; }
    }
    public static class Scribe_References { public static void Look<T>(ref T value, string key) where T : class {} }
    public static class Scribe_Collections
    {
        public static void Look(ref List<FollowerIndexEntry> entries, string key, LookMode mode)
        {
            if (Scribe.mode == LoadSaveMode.Saving) Scribe.data[key] = entries.ConvertAll(e => new FollowerIndexEntry { ideology=e.ideology, faction=e.faction, count=e.count });
            else if (Scribe.mode == LoadSaveMode.LoadingVars) entries = Scribe.data.TryGetValue(key, out var o) ? ((List<FollowerIndexEntry>)o).ConvertAll(e => new FollowerIndexEntry { ideology=e.ideology, faction=e.faction, count=e.count }) : null;
        }
    }
    public class RaceProperties { public bool Humanlike = true; }
    public class Pawn
    {
        public Faction Faction; public Ideo Ideo; public RaceProperties RaceProps = new(); public Faction HostFaction; public bool InCryptosleep, IsSlave, QuestLodger;
        public bool IsQuestLodger() => QuestLodger;
        public void SetFaction() {} public void Kill() {} public void SpawnSetup() {} public void DeSpawn() {} public void Destroy() {}
    }
    public class MapPawns { public void RegisterPawn() {} public void DeRegisterPawn() {} }
    public class Game { public FollowerIndex index; public T GetComponent<T>() where T : class => index as T; public void AddMap() {} public void DeinitAndRemoveMap() {} }
    public class GameComponent { public GameComponent() {} public GameComponent(Game g) {} public virtual void ExposeData() {} public virtual void GameComponentTick() {} }
    public class TickManager { public int TicksGame; }
    public static class Find { public static TickManager TickManager = new(); }
    public static class Current { public static Game Game; }
}
namespace IdeologyFactionFix
{
    public static class ColonyScope { public static bool Enabled = true; public static bool IsColony(Faction f) => f?.colony == true; }
    public static class RoleLoadGuard { public static bool Rebuilding; }
    public static class RenderFollowerCounts { public static void Invalidate() {} }
}
static class Program
{
    static void Check(bool value, string label) { if (!value) throw new Exception(label); Console.WriteLine("PASS " + label); }
    static void Main()
    {
        var a = new Faction { loadID=1 }; var b = new Faction { loadID=2 }; var x = new Ideo { id=1 }; var y = new Ideo { id=2 };
        var p = new Pawn { Faction=a, Ideo=x }; var p2 = new Pawn { Faction=b, Ideo=x }; var p3 = new Pawn { Faction=a, Ideo=y };
        PawnsFinder.pawns.AddRange(new[] { p,p2,p3 }); var game = new Game(); var index = new FollowerIndex(game); game.index=index; Current.Game=game;
        Check(!index.TryCount(x,a,out _), "UI cannot initialize shared index");
        Multiplayer.Client.Multiplayer.Ticking=true; index.GameComponentTick();
        Check(PawnsFinder.reads==1 && index.TryCount(x,a,out var n) && n==1 && index.TryCount(x,b,out n) && n==1 && index.TryCount(y,a,out n) && n==1, "one scan aggregates all factions and ideologies");
        Check(index.TryCount(new Ideo(),a,out n) && n==0 && PawnsFinder.reads==1, "missing key is zero without another scan");
        bool outer=FollowerIndex.BeginMutation(); bool inner=FollowerIndex.BeginMutation(); p.Ideo=y;
        Check(!index.TryCount(x,a,out _), "no cached or rebuilt result during nested mutation");
        FollowerIndex.EndMutation(inner); Check(!index.TryCount(x,a,out _), "outer mutation remains guarded"); FollowerIndex.EndMutation(outer);
        Multiplayer.Client.Multiplayer.Ticking=false; Check(!index.TryCount(y,a,out _), "UI cannot rebuild a dirty index");
        Multiplayer.Client.Multiplayer.Ticking=true; Check(index.TryCount(y,a,out n) && n==2 && PawnsFinder.reads==2, "simulation rebuilds immediately after change");
        Scribe.mode=LoadSaveMode.Saving; index.ExposeData();
        var joinedGame=new Game(); var joined=new FollowerIndex(joinedGame); joinedGame.index=joined;
        Scribe.mode=LoadSaveMode.LoadingVars; joined.ExposeData(); Scribe.mode=LoadSaveMode.PostLoadInit; joined.ExposeData(); Scribe.mode=LoadSaveMode.Inactive; Current.Game=joinedGame;
        Check(joined.TryCount(y,a,out n) && n==2 && PawnsFinder.reads==2, "join snapshot restores counts without scanning");
        Find.TickManager.TicksGame=2499; joined.GameComponentTick(); Check(PawnsFinder.reads==2, "no periodic scan before one game hour");
        Find.TickManager.TicksGame=2500; joined.GameComponentTick(); Check(PawnsFinder.reads==3, "hourly reconciliation scans once");
        var dirty=FollowerIndex.BeginMutation(); p.Faction=b; FollowerIndex.EndMutation(dirty);
        Scribe.mode=LoadSaveMode.Saving; joined.ExposeData(); var rejoinGame=new Game(); var rejoined=new FollowerIndex(rejoinGame); rejoinGame.index=rejoined;
        Scribe.mode=LoadSaveMode.LoadingVars; rejoined.ExposeData(); Scribe.mode=LoadSaveMode.PostLoadInit; rejoined.ExposeData(); Scribe.mode=LoadSaveMode.Inactive; Current.Game=rejoinGame;
        Multiplayer.Client.Multiplayer.Ticking=false; Check(!rejoined.TryCount(y,a,out _), "dirty state survives join snapshot");
        Multiplayer.Client.Multiplayer.Ticking=true; Check(rejoined.TryCount(y,a,out n) && n==1 && rejoined.TryCount(y,b,out n) && n==1, "first simulation read after dirty rejoin rebuilds correct factions");
        RoleLoadGuard.Rebuilding=true; Check(!rejoined.TryCount(y,a,out _), "load reconstruction never consumes partial index"); RoleLoadGuard.Rebuilding=false;
        var extra = new Pawn { Faction=a, Ideo=x, InCryptosleep=true }; PawnsFinder.pawns.Add(extra);
        bool change = FollowerIndex.BeginMutation(); FollowerIndex.EndMutation(change);
        Check(rejoined.TryCount(x,a,out n) && n==0, "cryptosleep pawn is excluded");
        change=FollowerIndex.BeginMutation(); extra.InCryptosleep=false; extra.IsSlave=true; FollowerIndex.EndMutation(change);
        Check(rejoined.TryCount(x,a,out n) && n==0, "slave pawn is excluded");
        change=FollowerIndex.BeginMutation(); extra.IsSlave=false; extra.QuestLodger=true; FollowerIndex.EndMutation(change);
        Check(rejoined.TryCount(x,a,out n) && n==0, "quest lodger is excluded");
        change=FollowerIndex.BeginMutation(); extra.QuestLodger=false; extra.HostFaction=b; FollowerIndex.EndMutation(change);
        Check(rejoined.TryCount(x,a,out n) && n==0, "hosted guest is excluded");
        change=FollowerIndex.BeginMutation(); extra.HostFaction=null; FollowerIndex.EndMutation(change);
        Check(rejoined.TryCount(x,a,out n) && n==1, "eligible pawn is included after transition");
    }
}
