using System;
using System.IO;
using HarmonyLib;
using Multiplayer.API;
using RimWorld.Planet;
using Verse;

namespace DesyncDiagnostics {
 // Records existing world pawn decisions; does not repeat GC or mothball checks.
 internal static class WorldPawnProbe {
  const int Capacity=65536, PerTickLimit=8192;
  struct Row { internal long Seq; internal int Tick,Pawn; internal string Event,Context,Detail; }
  static readonly Row[] rows=new Row[Capacity]; static readonly object gate=new object();
  static int next,count,lastTick=int.MinValue,atTick; static long total,skipped,errors; static bool installed;
  internal static void Install() {
   var h=new Harmony("simone.desyncdiagnostics.worldpawn");
   try {
    Patch(h,typeof(WorldPawns),"PassToWorld",nameof(Pass),false);
    Patch(h,typeof(WorldPawns),"AddPawn",nameof(Add),false);
    Patch(h,typeof(WorldPawns),"RemovePawn",nameof(Remove),false);
    Patch(h,typeof(WorldPawns),"RemoveAndDiscardPawnViaGC",nameof(Discard),false);
    Patch(h,typeof(WorldPawns),"ShouldMothball",nameof(Mothball),true);
    Patch(h,typeof(WorldPawnGC),"GetCriticalPawnReason",nameof(Critical),true);
    installed=true;Log.Message("[DesyncDiagnostics] "+Probe.Version+" world pawn journal installed.");
   } catch(Exception ex) {h.UnpatchAll(h.Id);Log.Warning("[DesyncDiagnostics] world pawn journal unavailable: "+ex);}
  }
  static void Patch(Harmony h,Type type,string method,string hook,bool postfix) {
   var target=AccessTools.DeclaredMethod(type,method); if(target==null)throw new MissingMethodException(type.FullName,method);
   var patch=new HarmonyMethod(typeof(WorldPawnProbe),hook); if(postfix)h.Patch(target,postfix:patch);else h.Patch(target,prefix:patch);
  }
  static void Pass(Pawn pawn,PawnDiscardDecideMode discardMode) => Safe(pawn,"pass","mode="+discardMode);
  static void Add(Pawn p) => Safe(p,"add",null);
  static void Remove(Pawn p) => Safe(p,"remove",null);
  static void Discard(Pawn p) => Safe(p,"gc.discard",null);
  static void Mothball(Pawn p,bool __result) => Safe(p,"mothball","result="+__result);
  static void Critical(Pawn pawn,string __result) => Safe(pawn,"gc.critical","reason="+(__result??"-"));
  static void Safe(Pawn p,string kind,string detail) {
   if(!installed||!MP.IsInMultiplayer)return;
   try {
    int tick=Find.TickManager?.TicksGame??-1;
    string context=MP.InInterface?"interface":MP.IsExecutingSyncCommand?"command":"simulation";
    string state="def="+(p?.def?.defName??"-")+";name="+(p?.Name?.ToStringShort??"-")+";dead="+(p?.Dead??false)+";destroyed="+(p?.Destroyed??false)+";spawned="+(p?.Spawned??false)+";"+(detail??"");
    lock(gate) {
     if(lastTick!=tick){lastTick=tick;atTick=0;}if(atTick++>=PerTickLimit){skipped++;return;}
     rows[next]=new Row{Seq=total++,Tick=tick,Pawn=p?.thingIDNumber??0,Event=kind,Context=context,Detail=state};next=(next+1)%Capacity;if(count<Capacity)count++;
    }
   } catch {System.Threading.Interlocked.Increment(ref errors);}
  }
  static string Clean(string s)=>(s??"-").Replace('\t',' ').Replace('\r',' ').Replace('\n',' ');
  internal static void Write(string dir,string stamp) {
   if(!installed)return;lock(gate)using(var w=new StreamWriter(Path.Combine(dir,"WorldPawns-"+stamp+".tsv"))) {
    w.WriteLine("# DesyncDiagnostics "+Probe.Version+" captured="+total+" retained="+count+" evicted="+(total-count)+" skipped="+skipped+" errors="+errors+" perTickLimit="+PerTickLimit);
    w.WriteLine("seq\ttick\tpawn\tcontext\tevent\tdetail");int first=(next-count+Capacity)%Capacity;
    for(int i=0;i<count;i++){var r=rows[(first+i)%Capacity];w.WriteLine(string.Join("\t",new object[]{r.Seq,r.Tick,r.Pawn,Clean(r.Context),Clean(r.Event),Clean(r.Detail)}));}
   }
  }
 }
}
