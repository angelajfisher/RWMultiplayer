using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using HarmonyLib;
using Multiplayer.API;
using RimWorld;
using Verse;
using Verse.AI;

namespace DesyncDiagnostics {
 // The hooks report the checks already made by the game; none are replayed.
 internal static class HaulSelectionProbe {
  const int Capacity=4096, PerTickLimit=128, DetailLimit=32768;
  sealed class Scope {
   internal int Tick,Map,Pawn,Omitted,QuietGroups; internal ulong Before; internal string Start;
   internal readonly StringBuilder Details=new StringBuilder();
   internal void Add(string value) {
    if(Details.Length+value.Length+1>DetailLimit) { Omitted++; return; }
    if(Details.Length>0) Details.Append('|'); Details.Append(value);
   }
  }
  struct Phase { internal bool Valid; internal ulong Before; }
  struct Row { internal long Seq; internal int Tick,Map,Pawn,Omitted; internal ulong Before,After; internal string Event,Start,Result,Details,Error; }
  static readonly Row[] rows=new Row[Capacity]; static readonly object gate=new object();
  static readonly MethodInfo rng=AccessTools.PropertyGetter(typeof(Rand),"StateCompressed");
  [ThreadStatic] static Scope current;
  static int next,count,lastTick=int.MinValue,atTick; static long total,errors,skipped; static bool installed;
  static ulong Rng() => (ulong)rng.Invoke(null,null);
  static string Cell(IntVec3 p) => p.x+":"+p.z;
  static string ThingInfo(Thing t) => t==null?"null":(t.def?.defName??"?")+"#"+t.thingIDNumber+"@"+Cell(t.PositionHeld)+":spawned="+t.Spawned;
  static string Group(ISlotGroup group) {
   if(group==null) return "null";
   if(group is SlotGroup slot) { var parent=slot.parent; if(parent is Thing thing) return ThingInfo(thing); if(parent is Zone zone) return zone.GetType().FullName+"#"+zone.ID; return parent?.GetType().FullName??"null"; }
   return group.GetType().FullName;
  }
  internal static void Install() {
   var h=new Harmony("simone.desyncdiagnostics.haulselection");
   try {
    var select=AccessTools.DeclaredMethod(typeof(JobGiver_Haul),"TryGiveJob");
    var validator=typeof(JobGiver_Haul).GetNestedTypes(BindingFlags.Public|BindingFlags.NonPublic)
     .SelectMany(AccessTools.GetDeclaredMethods).SingleOrDefault(m=>m.Name.Contains("<TryGiveJob>g__Validator|") && m.ReturnType==typeof(bool) && m.GetParameters().Length==1 && m.GetParameters()[0].ParameterType==typeof(Thing));
    var search=AccessTools.DeclaredMethod(typeof(StoreUtility),"TryFindBestBetterStoreCellFor");
    var worker=AccessTools.DeclaredMethod(typeof(StoreUtility),"TryFindBestBetterStoreCellForWorker");
    var start=AccessTools.DeclaredMethod(typeof(Pawn_JobTracker),"StartJob");
    if(select==null||validator==null||search==null||worker==null||start==null||rng==null||trackerPawn==null) throw new MissingMethodException("haul selection hooks");
    Patch(h,select,nameof(Begin),nameof(End),nameof(Finish));
    Patch(h,validator,nameof(PhaseBegin),nameof(ValidatorEnd));
    Patch(h,search,nameof(PhaseBegin),nameof(SearchEnd));
    Patch(h,worker,nameof(PhaseBegin),nameof(WorkerEnd));
    Patch(h,start,nameof(StartBegin),nameof(StartEnd));
    installed=true; Log.Message("[DesyncDiagnostics] "+Probe.Version+" haul selection and storage journal installed.");
   } catch(Exception ex) { h.UnpatchAll(h.Id); Log.Warning("[DesyncDiagnostics] haul selection journal unavailable: "+ex); }
  }
  static void Patch(Harmony h,MethodInfo target,string prefix,string postfix,string finalizer=null) {
   h.Patch(target,prefix:new HarmonyMethod(typeof(HaulSelectionProbe),prefix){priority=Priority.First},
    postfix:new HarmonyMethod(typeof(HaulSelectionProbe),postfix){priority=Priority.Last},
    finalizer:finalizer==null?null:new HarmonyMethod(typeof(HaulSelectionProbe),finalizer){priority=Priority.Last});
  }
  static void Begin(Pawn pawn,ref Scope __state) {
   __state=null; if(!installed||!MP.IsInMultiplayer||MP.InInterface||pawn?.MapHeld==null) return;
   try {
    int tick=Find.TickManager?.TicksGame??-1;
    if(tick!=lastTick) { lastTick=tick; atTick=0; }
    if(atTick++>=PerTickLimit||current!=null) { skipped++; return; }
    __state=new Scope {Tick=tick,Map=pawn.MapHeld.uniqueID,Pawn=pawn.thingIDNumber,Before=Rng(),Start="def="+pawn.def?.defName+";pos="+Cell(pawn.Position)+";job="+pawn.CurJob?.def?.defName}; current=__state;
   } catch { System.Threading.Interlocked.Increment(ref errors); __state=null; }
  }
  static void End(Job __result,Scope __state) {
   if(__state==null) return;
   try { Save(__state,"selection",__result==null?"null":(__result.def?.defName+";A="+__result.targetA+";B="+__result.targetB),null); }
   catch { System.Threading.Interlocked.Increment(ref errors); }
  }
  static Exception Finish(Exception __exception,Scope __state) {
   if(__state==null) return __exception;
   try {
    if(__exception!=null) Save(__state,"selection","unknown",__exception.GetType().FullName);
    if(ReferenceEquals(current,__state)) current=null; else System.Threading.Interlocked.Increment(ref errors);
   } catch { System.Threading.Interlocked.Increment(ref errors); }
   return __exception;
  }
  static void PhaseBegin(ref Phase __state) {
   __state=default; if(current==null) return;
   try { __state=new Phase {Valid=true,Before=Rng()}; } catch { System.Threading.Interlocked.Increment(ref errors); }
  }
  static void ValidatorEnd(Thing t,bool __result,Phase __state) {
   if(!__state.Valid||current==null) return;
   try { current.Add("candidate="+ThingInfo(t)+",valid="+__result+",rng="+__state.Before+":"+Rng()); } catch { System.Threading.Interlocked.Increment(ref errors); }
  }
  static void SearchEnd(Thing t,IntVec3 foundCell,bool __result,Phase __state) {
   if(!__state.Valid||current==null) return;
   try { current.Add("storage="+ThingInfo(t)+",result="+__result+",cell="+Cell(foundCell)+",rng="+__state.Before+":"+Rng()); } catch { System.Threading.Interlocked.Increment(ref errors); }
  }
  static void WorkerEnd(Thing t,ISlotGroup slotGroup,bool needAccurateResult,IntVec3 closestSlot,Phase __state) {
   if(!__state.Valid||current==null) return;
   try { var after=Rng(); if(after==__state.Before) { current.QuietGroups++; return; } current.Add("group="+Group(slotGroup)+",item="+ThingInfo(t)+",accurate="+needAccurateResult+",closest="+Cell(closestSlot)+",rng="+__state.Before+":"+after); } catch { System.Threading.Interlocked.Increment(ref errors); }
  }
  static readonly FieldInfo trackerPawn=AccessTools.Field(typeof(Pawn_JobTracker),"pawn");
  static void StartBegin(Pawn_JobTracker __instance,ThinkNode jobGiver,ref Scope __state) {
   __state=null; if(!installed||!MP.IsInMultiplayer||MP.InInterface||!(jobGiver is JobGiver_Haul)) return;
   try {
    var p=(Pawn)trackerPawn.GetValue(__instance); if(p?.MapHeld==null) return;
    int tick=Find.TickManager?.TicksGame??-1; if(tick!=lastTick) { lastTick=tick; atTick=0; }
    if(atTick++>=PerTickLimit) { skipped++; return; }
    __state=new Scope {Tick=tick,Map=p.MapHeld.uniqueID,Pawn=p.thingIDNumber,Before=Rng(),Start="pos="+Cell(p.Position)+";previous="+p.CurJob?.def?.defName};
   } catch { System.Threading.Interlocked.Increment(ref errors); }
  }
  static void StartEnd(Pawn_JobTracker __instance,Scope __state) {
   if(__state==null) return;
   try { var j=__instance.curJob; Save(__state,"job.start",j==null?"null":j.def?.defName+";A="+j.targetA+";B="+j.targetB,null); }
   catch { System.Threading.Interlocked.Increment(ref errors); }
  }
  static void Save(Scope s,string ev,string result,string error) {
   var r=new Row {Tick=s.Tick,Map=s.Map,Pawn=s.Pawn,Before=s.Before,After=Rng(),Event=ev,Start=s.Start+";quietGroups="+s.QuietGroups,Result=result,Details=s.Details.ToString(),Omitted=s.Omitted,Error=error};
   lock(gate) { r.Seq=total++;rows[next]=r;next=(next+1)%Capacity;if(count<Capacity)count++; }
  }
  static string Clean(string s)=>(s??"-").Replace('\t',' ').Replace('\r',' ').Replace('\n',' ');
  internal static void Write(string dir,string stamp) {
   if(!installed) return;
   lock(gate) using(var w=new StreamWriter(Path.Combine(dir,"HaulSelection-"+stamp+".tsv"))) {
    w.WriteLine("# DesyncDiagnostics "+Probe.Version+" captured="+total+" retained="+count+" evicted="+(total-count)+" skipped="+skipped+" errors="+errors+" perTickLimit="+PerTickLimit+" detailLimit="+DetailLimit);
    w.WriteLine("seq\ttick\tmap\tpawn\tevent\trandBefore\trandAfter\tstart\tresult\tomitted\tdetails\terror");
    int first=(next-count+Capacity)%Capacity;
    for(int i=0;i<count;i++) { var r=rows[(first+i)%Capacity]; w.WriteLine(string.Join("\t",new object[]{r.Seq,r.Tick,r.Map,r.Pawn,Clean(r.Event),r.Before,r.After,Clean(r.Start),Clean(r.Result),r.Omitted,Clean(r.Details),Clean(r.Error)})); }
   }
  }
 }
}
