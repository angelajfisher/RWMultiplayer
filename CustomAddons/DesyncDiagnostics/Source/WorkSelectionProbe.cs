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
 // Records existing work-selection results. It never calls a work check itself.
 internal static class WorkSelectionProbe {
  const int Capacity=8192, DetailLimit=16384, PerTickLimit=512;
  sealed class Scope {
   internal int Tick,Map,Pawn,Checks,Candidates,Omitted; internal ulong Before;
   internal string Start; internal readonly StringBuilder Details=new StringBuilder();
   internal void Add(string text) {
    if(Details.Length+text.Length+1>DetailLimit) { Omitted++; return; }
    if(Details.Length>0) Details.Append('|'); Details.Append(text);
   }
  }
  struct Row { internal long Seq; internal int Tick,Map,Pawn,Checks,Candidates,Omitted; internal ulong Before,After; internal string Event,Start,Result,Details,Error; }
  static readonly Row[] rows=new Row[Capacity]; static readonly object gate=new object();
  [ThreadStatic] static Stack<Scope> scopes;
  static int next,count,budgetTick=int.MinValue,tickRows; static long total,errors,skipped; static bool installed;
  static FieldInfo scannerField;
  static readonly MethodInfo rng=AccessTools.PropertyGetter(typeof(Rand),"StateCompressed");
  static readonly FieldInfo nextJob=AccessTools.Field(typeof(UniqueIDsManager),"nextJobID");
  static ulong Rng() => (ulong)rng.Invoke(null,null);
  static Scope Current => scopes!=null&&scopes.Count>0?scopes.Peek():null;
  static bool Active => installed&&MP.IsInMultiplayer&&!MP.InInterface;
  internal static void Install() {
   var h=new Harmony("simone.desyncdiagnostics.workselection");
   try {
    var select=AccessTools.DeclaredMethod(typeof(JobGiver_Work),"TryIssueJobPackage");
    var usable=AccessTools.DeclaredMethod(typeof(JobGiver_Work),"PawnCanUseWorkGiver");
    var priority=AccessTools.DeclaredMethod(typeof(JobGiver_Work),"GetPriority");
    if(select==null||usable==null||priority==null||rng==null) throw new MissingMethodException("work-selection hook missing");
    h.Patch(select,prefix:new HarmonyMethod(typeof(WorkSelectionProbe),nameof(Begin)){priority=Priority.First},
     postfix:new HarmonyMethod(typeof(WorkSelectionProbe),nameof(End)){priority=Priority.Last},
     finalizer:new HarmonyMethod(typeof(WorkSelectionProbe),nameof(Finish)){priority=Priority.Last});
    h.Patch(usable,postfix:new HarmonyMethod(typeof(WorkSelectionProbe),nameof(Usable)){priority=Priority.Last});
    h.Patch(priority,postfix:new HarmonyMethod(typeof(WorkSelectionProbe),nameof(PriorityResult)){priority=Priority.Last});
    var validators=typeof(JobGiver_Work).GetNestedTypes(BindingFlags.Public|BindingFlags.NonPublic)
     .SelectMany(t=>t.GetMethods(BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.DeclaredOnly))
     .Where(m=>m.Name.Contains("<TryIssueJobPackage>g__Validator|")&&m.ReturnType==typeof(bool)&&
       m.GetParameters().Length==1&&m.GetParameters()[0].ParameterType==typeof(Thing)).ToArray();
    if(validators.Length==1) {
     scannerField=AccessTools.Field(validators[0].DeclaringType,"scanner");
     if(scannerField!=null) h.Patch(validators[0],postfix:new HarmonyMethod(typeof(WorkSelectionProbe),nameof(Validator)){priority=Priority.Last});
    }
    if(validators.Length!=1||scannerField==null) Log.Warning("[DesyncDiagnostics] Work candidate validator not available; giver results still recorded.");
    installed=true;
    Log.Message("[DesyncDiagnostics] Work-selection journal installed for all pawns; candidate validator="+(validators.Length==1&&scannerField!=null)+".");
   } catch(Exception ex) { h.UnpatchAll(h.Id); Log.Warning("[DesyncDiagnostics] Work-selection journal unavailable: "+ex); }
  }
  static string ThingInfo(Thing t) {
   if(t==null) return "null";
   var p=t.PositionHeld;
   return (t.def?.defName??"?")+"#"+t.thingIDNumber+"@"+p.x+","+p.z+":spawned="+t.Spawned;
  }
  static string Target(LocalTargetInfo t) => t.HasThing?ThingInfo(t.Thing):t.IsValid?"cell="+t.Cell.x+","+t.Cell.z:"invalid";
  static string JobInfo(Job j) => j==null?"null":(j.def?.defName??"?")+"#"+j.loadID+":giver="+(j.workGiverDef?.defName??"null")+
   ":A="+Target(j.targetA)+":B="+Target(j.targetB)+":C="+Target(j.targetC)+":queueA="+(j.targetQueueA?.Count??0)+":queueB="+(j.targetQueueB?.Count??0);
  static string PawnInfo(Pawn p) => "position="+p.Position.x+","+p.Position.z+";faction="+(p.Faction?.loadID??-1)+";current="+JobInfo(p.CurJob)+";nextJob="+(nextJob?.GetValue(Find.UniqueIDsManager)?.ToString()??"unknown");
  static void Begin(JobGiver_Work __instance,Pawn pawn,ref Scope __state) {
   __state=null; if(!Active||pawn==null) return;
   try {
    __state=new Scope {Tick=Find.TickManager?.TicksGame??-1,Map=pawn.MapHeld?.uniqueID??0,Pawn=pawn.thingIDNumber,Before=Rng(),Start=PawnInfo(pawn)+";emergency="+__instance.emergency};
    (scopes??=new Stack<Scope>()).Push(__state);
   } catch { System.Threading.Interlocked.Increment(ref errors); __state=null; }
  }
  static void Usable(WorkGiver giver,bool __result) {
   var s=Current; if(s==null)return;
   try { s.Checks++; s.Add("giver:"+(giver?.def?.defName??"null")+":usable="+__result); }
   catch { System.Threading.Interlocked.Increment(ref errors); }
  }
  static void Validator(object __instance,Thing t,bool __result) {
   var s=Current; if(s==null)return;
   try { s.Candidates++; var giver=scannerField.GetValue(__instance) as WorkGiver;
    s.Add("candidate:"+(giver?.def?.defName??"null")+":"+ThingInfo(t)+":valid="+__result);
   } catch { System.Threading.Interlocked.Increment(ref errors); }
  }
  static void End(ThinkResult __result,Scope __state) {
   if(__state==null)return;
   try { Save(new Row {Tick=__state.Tick,Map=__state.Map,Pawn=__state.Pawn,Event="selection",Before=__state.Before,After=Rng(),Start=__state.Start,
    Result=JobInfo(__result.Job),Checks=__state.Checks,Candidates=__state.Candidates,Omitted=__state.Omitted,Details=__state.Details.ToString()}); }
   catch { System.Threading.Interlocked.Increment(ref errors); }
  }
  static Exception Finish(Exception __exception,Scope __state) {
   if(__state==null)return __exception;
   try {
    if(__exception!=null) Save(new Row {Tick=__state.Tick,Map=__state.Map,Pawn=__state.Pawn,Event="exception",Before=__state.Before,After=Rng(),Start=__state.Start,Error=__exception.GetType().FullName+": "+__exception.Message});
    if(scopes!=null&&scopes.Count>0&&ReferenceEquals(scopes.Peek(),__state)) scopes.Pop();
    else { scopes?.Clear(); System.Threading.Interlocked.Increment(ref errors); }
   } catch { System.Threading.Interlocked.Increment(ref errors); }
   return __exception;
  }
  static void PriorityResult(Pawn pawn,float __result) {
   if(!Active||pawn==null)return;
   try { Save(new Row {Tick=Find.TickManager?.TicksGame??-1,Map=pawn.MapHeld?.uniqueID??0,Pawn=pawn.thingIDNumber,Event="priority",Result=__result.ToString("R",System.Globalization.CultureInfo.InvariantCulture)}); }
   catch { System.Threading.Interlocked.Increment(ref errors); }
  }
  static void Save(Row row) { lock(gate) {
   if(row.Tick!=budgetTick) { budgetTick=row.Tick; tickRows=0; }
   if(tickRows++>=PerTickLimit) { skipped++; return; }
   row.Seq=total++; rows[next]=row; next=(next+1)%Capacity; if(count<Capacity)count++;
  } }
  static string Clean(string s)=>(s??"-").Replace('\t',' ').Replace('\r',' ').Replace('\n',' ');
  internal static void Write(string dir,string stamp) {
   if(!installed)return;
   lock(gate) using(var w=new StreamWriter(Path.Combine(dir,"WorkSelection-"+stamp+".tsv"))) {
    w.WriteLine("# DesyncDiagnostics "+Probe.Version+" captured="+total+" retained="+count+" evicted="+(total-count)+" skipped="+skipped+" errors="+errors+" perTickLimit="+PerTickLimit+" detailLimit="+DetailLimit);
    w.WriteLine("seq\ttick\tmap\tpawn\tevent\trandBefore\trandAfter\tstart\tresult\tchecks\tcandidates\tomitted\tdetails\terror");
    int first=(next-count+Capacity)%Capacity;
    for(int i=0;i<count;i++) { var r=rows[(first+i)%Capacity]; w.WriteLine(string.Join("\t",new object[]{r.Seq,r.Tick,r.Map,r.Pawn,Clean(r.Event),r.Before,r.After,Clean(r.Start),Clean(r.Result),r.Checks,r.Candidates,r.Omitted,Clean(r.Details),Clean(r.Error)})); }
   }
  }
 }
}
