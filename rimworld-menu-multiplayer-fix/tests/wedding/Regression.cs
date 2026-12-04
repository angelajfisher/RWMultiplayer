using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using MenuMultiplayerFix;
using Verse;
using RimWorld;
using Verse.AI.Group;
using Multiplayer.API;

// Minimal engine/API doubles. Exercise production command, not Harmony/network transport.
namespace HarmonyLib {
 public static class Priority {public const int First=800;}
 public class HarmonyMethod {public int priority;public HarmonyMethod(Type t,string n){} }
 public class Harmony {public MethodInfo Patched;public void Patch(MethodInfo m,HarmonyMethod prefix=null){Patched=m;} }
 public static class AccessTools {
  public static Type TypeByName(string n)=>typeof(RomanceOnTheRim.Comp_MarriageStarter);
  public static FieldInfo Field(Type t,string n)=>t.GetField(n);
  public static MethodInfo DeclaredMethod(Type t,string n,Type[] a)=>t.GetMethod(n,a);
 }
}
namespace Multiplayer.API {
 public enum SyncContext {CurrentMap=16}
 public sealed class Registration {public Type Type;public string Name;public SyncContext Context;public bool CancelNull;public Registration SetContext(SyncContext c){Context=c;return this;}public Registration CancelIfAnyArgNull(){CancelNull=true;return this;} }
 public static class MP {public static bool IsInMultiplayer,IsExecutingSyncCommand;public static Registration Registered;public static Registration RegisterSyncMethod(Type t,string n){return Registered=new Registration{Type=t,Name=n};} }
}
namespace Verse {
 public class ThingDef {}
 public class Faction {}
 public class Thing {public bool Spawned=true,Destroyed;public Map Map;public ThingDef def;public Faction Faction;public int Position;}
 public class Pawn:Thing {public bool Dead;public Relations relations=new Relations();public string LabelShort="pawn";public object Named(string n)=>this;}
 public class Relations {public HashSet<Pawn> Fiances=new HashSet<Pawn>();public bool DirectRelationExists(object d,Pawn p)=>Fiances.Contains(p);}
 public class ThingComp {public Thing parent;}
 public struct Pair<A,B>{public A First;public B Second;public Pair(A a,B b){First=a;Second=b;} }
 public class Map {public LordManager lordManager=new LordManager();}
 public class LordManager {public List<Lord> lords=new List<Lord>();}
 public static class Find {public static Map CurrentMap;}
 public struct TargetInfo {public TargetInfo(int p,Map m){} }
 public static class Messages {public static List<string> Rejections=new List<string>();public static void Message(string s,object type,bool historical){Rejections.Add(s);}public static void Message(string s,TargetInfo target,object type){} }
 public static class Translation {public static string Translate(this string s,params object[] args)=>s;}
 public static class Log {public static void Message(string s){} }
}
namespace Verse.AI.Group {
 public class LordJob {public bool OrganizerIsStartingPawn=true;}
 public class Lord {public LordJob LordJob;}
 public static class LordMaker {public static List<(Faction, LordJob,Map,Pawn[])> Calls=new List<(Faction,LordJob,Map,Pawn[])>();public static void MakeNewLord(Faction f,LordJob job,Map map,Pawn[] pawns){Calls.Add((f,job,map,pawns));map.lordManager.lords.Add(new Lord{LordJob=job});} }
}
namespace RimWorld {
 public static class ThingDefOf {public static ThingDef MarriageSpot=new ThingDef();}
 public static class PawnRelationDefOf {public static object Fiance=new object();}
 public static class MessageTypeDefOf {public static object PositiveEvent=new object(),RejectInput=new object();}
 public static class MarriageSpotUtility {public static bool Valid=true;public static bool IsValidMarriageSpotFor(int p,Pawn a,Pawn b,StringBuilder reason)=>Valid;}
 public class LordJob_Joinable_MarriageCeremony:LordJob {public Pawn firstPawn,secondPawn;public int spot;public LordJob_Joinable_MarriageCeremony(Pawn a,Pawn b,int p){firstPawn=a;secondPawn=b;spot=p;} }
}
namespace RomanceOnTheRim {
 public class Comp_MarriageStarter:ThingComp {public Pair<Pawn,Pawn>? AssignedMarryingCouple;public void TryStartMarriageCeremonyManually(){} }
}
class Regression {
 static int checks;
 static void Check(bool v,string why){checks++;if(!v)throw new Exception(why);}
 static (Thing,Pawn,Pawn) Fixture(){var map=new Map();Find.CurrentMap=map;var faction=new Faction();var s=new Thing{Map=map,def=ThingDefOf.MarriageSpot,Faction=faction,Position=190};var a=new Pawn{Map=map,Faction=faction};var b=new Pawn{Map=map,Faction=faction};a.relations.Fiances.Add(b);b.relations.Fiances.Add(a);MP.IsInMultiplayer=true;MP.IsExecutingSyncCommand=true;MarriageSpotUtility.Valid=true;return(s,a,b);}
 static void NoCreation(Action action,string why){int n=LordMaker.Calls.Count;action();Check(LordMaker.Calls.Count==n,why);}
 static void Main(){
  var h=new HarmonyLib.Harmony();WeddingSyncPatch.Install(h);
  Check(MP.Registered.Type==typeof(WeddingSyncPatch)&&MP.Registered.Name=="StartWedding","Wrong command registration");
  Check(MP.Registered.Context==SyncContext.CurrentMap&&MP.Registered.CancelNull,"Missing context or null cancellation");Check(h.Patched.Name=="TryStartMarriageCeremonyManually","Wrong interception target");
  var(s,a,b)=Fixture();var ui=new RomanceOnTheRim.Comp_MarriageStarter{parent=s,AssignedMarryingCouple=new Pair<Pawn,Pawn>(a,b)};
  Check(WeddingSyncPatch.TryGetRequest(ui,out var spot,out var first,out var second),"Selection extraction failed");
  ui.AssignedMarryingCouple=null;MP.IsExecutingSyncCommand=false;
  NoCreation(()=>WeddingSyncPatch.StartWedding(spot,first,second),"UI executed ceremony directly");
  MP.IsExecutingSyncCommand=true;WeddingSyncPatch.StartWedding(spot,first,second);
  var job=(LordJob_Joinable_MarriageCeremony)LordMaker.Calls[^1].Item2;
  Check(job.firstPawn==a&&job.secondPawn==b&&job.spot==s.Position,"Dialog cleanup lost payload");
  Check(LordMaker.Calls[^1].Item3==s.Map,"Wrong target map");
  NoCreation(()=>WeddingSyncPatch.StartWedding(s,a,b),"Duplicate click made a second ceremony");
  (s,a,b)=Fixture();s.Map.lordManager.lords.Add(new Lord{LordJob=new LordJob_Joinable_MarriageCeremony(a,b,0)});
  NoCreation(()=>WeddingSyncPatch.StartWedding(s,a,b),"Automatic wedding duplicated");
  (s,a,b)=Fixture();b.relations.Fiances.Clear();NoCreation(()=>WeddingSyncPatch.StartWedding(s,a,b),"Broken engagement accepted");
  (s,a,b)=Fixture();b.Dead=true;NoCreation(()=>WeddingSyncPatch.StartWedding(s,a,b),"Dead fiance accepted");
  (s,a,b)=Fixture();s.Spawned=false;NoCreation(()=>WeddingSyncPatch.StartWedding(s,a,b),"Removed spot accepted");
  (s,a,b)=Fixture();b.Map=new Map();NoCreation(()=>WeddingSyncPatch.StartWedding(s,a,b),"Pawn on different map accepted");
  (s,a,b)=Fixture();Find.CurrentMap=new Map();NoCreation(()=>WeddingSyncPatch.StartWedding(s,a,b),"Wrong execution map accepted");
  (s,a,b)=Fixture();MarriageSpotUtility.Valid=false;NoCreation(()=>WeddingSyncPatch.StartWedding(s,a,b),"Invalid spot still created ceremony");
  (s,a,b)=Fixture();NoCreation(()=>WeddingSyncPatch.StartWedding(s,a,a),"Self-marriage accepted");
  NoCreation(()=>WeddingSyncPatch.StartWedding(null,a,b),"Missing reference accepted");
  MP.IsInMultiplayer=false;Check(WeddingSyncPatch.Prefix(ui),"Single-player intercepted");
  MP.IsInMultiplayer=true;MP.IsExecutingSyncCommand=false;Check(!WeddingSyncPatch.Prefix(ui),"Missing selection fell through to unsafe original");
  // Independent peer fixture with no local UI state receives the same identities.
  (s,a,b)=Fixture();WeddingSyncPatch.StartWedding(s,a,b);job=(LordJob_Joinable_MarriageCeremony)LordMaker.Calls[^1].Item2;
  Check(job.firstPawn==a&&job.secondPawn==b,"Remote peer depended on dialog state");
  Console.WriteLine($"PASS: {checks} production wedding command checks. Actual network transport/Harmony injection not exercised.");
 }
}
