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
 // Record only the checks and job-giver calls that the game already makes.
 internal static class JoySelectionProbe {
  const int Capacity=4096, PerTickLimit=128, DetailLimit=32768;
  sealed class Scope {
   internal int Tick,Map,Pawn,Omitted; internal ulong Before; internal string Start,Event;
   internal readonly StringBuilder Details=new StringBuilder();
   internal void Add(string value) { if(Details.Length+value.Length+1>DetailLimit) { Omitted++; return; } if(Details.Length>0) Details.Append('|'); Details.Append(value); }
  }
  struct Phase { internal bool Valid; internal ulong Before; }
  struct Row { internal long Seq; internal int Tick,Map,Pawn,Omitted; internal ulong Before,After; internal string Event,Start,Result,Details,Error; }
  static readonly Row[] rows=new Row[Capacity]; static readonly object gate=new object();
  static readonly MethodInfo rng=AccessTools.PropertyGetter(typeof(Rand),"StateCompressed");
  [ThreadStatic] static Scope current;
  static int next,count,lastTick=int.MinValue,atTick,hookCount,hookFailures; static long total,errors,skipped; static bool installed;
  static ulong Rng() => (ulong)rng.Invoke(null,null);
  static string Cell(IntVec3 p)=>p.x+":"+p.z;
  static string JobInfo(Job j)=>j==null?"null":j.def?.defName+";A="+j.targetA+";B="+j.targetB;
  internal static void Install() {
   var h=new Harmony("simone.desyncdiagnostics.joyselection");
   try {
    var select=AccessTools.DeclaredMethod(typeof(JobGiver_GetJoy),"TryGiveJob",new[]{typeof(Pawn)});
    var bored=AccessTools.DeclaredMethod(typeof(JoyToleranceSet),"BoredOf",new[]{typeof(JoyKindDef)});
    var idle=AccessTools.DeclaredMethod(typeof(JobGiver_IdleJoy),"TryGiveJob",new[]{typeof(Pawn)});
    var priority=AccessTools.DeclaredMethod(typeof(ThinkNode_Priority_GetJoy),"GetPriority",new[]{typeof(Pawn)});
    if(select==null||bored==null||idle==null||priority==null||rng==null) throw new MissingMethodException("joy selection hooks");
    h.Patch(select,prefix:new HarmonyMethod(typeof(JoySelectionProbe),nameof(Begin)){priority=Priority.First},postfix:new HarmonyMethod(typeof(JoySelectionProbe),nameof(End)){priority=Priority.Last},finalizer:new HarmonyMethod(typeof(JoySelectionProbe),nameof(Finish)){priority=Priority.Last});
    h.Patch(idle,prefix:new HarmonyMethod(typeof(JoySelectionProbe),nameof(IdleBegin)){priority=Priority.First},postfix:new HarmonyMethod(typeof(JoySelectionProbe),nameof(IdleEnd)){priority=Priority.Last},finalizer:new HarmonyMethod(typeof(JoySelectionProbe),nameof(IdleFinish)){priority=Priority.Last});
    h.Patch(priority,prefix:new HarmonyMethod(typeof(JoySelectionProbe),nameof(PriorityBegin)){priority=Priority.First},postfix:new HarmonyMethod(typeof(JoySelectionProbe),nameof(PriorityEnd)){priority=Priority.Last});
    h.Patch(bored,postfix:new HarmonyMethod(typeof(JoySelectionProbe),nameof(Bored)){priority=Priority.Last});
    var methods=new HashSet<MethodInfo>();
    foreach(var t in typeof(JoyGiver).AllSubclassesNonAbstract().Concat(new[]{typeof(JoyGiver)}))
     foreach(var n in new[]{"CanBeGivenTo","GetChance","TryGiveJob"}) {
      var m=AccessTools.DeclaredMethod(t,n,new[]{typeof(Pawn)});
      if(m!=null&&!m.IsAbstract&&m.GetMethodBody()!=null) methods.Add(m);
     }
    foreach(var m in methods) {
     string end=m.Name=="CanBeGivenTo"?nameof(CanEnd):m.Name=="GetChance"?nameof(ChanceEnd):nameof(AttemptEnd);
     try { h.Patch(m,prefix:new HarmonyMethod(typeof(JoySelectionProbe),nameof(PhaseBegin)){priority=Priority.First},postfix:new HarmonyMethod(typeof(JoySelectionProbe),end){priority=Priority.Last}); hookCount++; }
     catch(Exception e) { hookFailures++; throw new InvalidOperationException("joy hook unavailable: "+m.DeclaringType?.FullName+"."+m.Name,e); }
    }
    installed=true; Log.Message("[DesyncDiagnostics] "+Probe.Version+" joy selection journal installed; worker hooks="+hookCount+" failed="+hookFailures+".");
   } catch(Exception e) { h.UnpatchAll(h.Id); Log.Warning("[DesyncDiagnostics] joy selection journal unavailable: "+e); }
  }
  static void Begin(Pawn pawn,ref Scope __state) {
   __state=null; if(!installed||!MP.IsInMultiplayer||MP.InInterface||pawn?.MapHeld==null) return;
   try {
    int tick=Find.TickManager?.TicksGame??-1; if(tick!=lastTick) {lastTick=tick;atTick=0;}
    if(atTick++>=PerTickLimit||current!=null) {skipped++;return;}
    __state=new Scope{Event="joy",Tick=tick,Map=pawn.MapHeld.uniqueID,Pawn=pawn.thingIDNumber,Before=Rng(),Start="def="+pawn.def?.defName+";pos="+Cell(pawn.Position)+";job="+pawn.CurJob?.def?.defName};current=__state;
   } catch {System.Threading.Interlocked.Increment(ref errors);__state=null;}
  }
  static void End(Job __result,Scope __state) { if(__state==null)return;try{Save(__state,JobInfo(__result),null);}catch{System.Threading.Interlocked.Increment(ref errors);} }
  static Exception Finish(Exception __exception,Scope __state) {
   if(__state==null)return __exception;
   try {if(__exception!=null)Save(__state,"unknown",__exception.GetType().FullName);if(ReferenceEquals(current,__state))current=null;else System.Threading.Interlocked.Increment(ref errors);}
   catch{System.Threading.Interlocked.Increment(ref errors);}return __exception;
  }
  static void PriorityBegin(Pawn pawn,ref Scope __state) {
   __state=null;if(!installed||!MP.IsInMultiplayer||MP.InInterface||pawn?.MapHeld==null)return;
   try{int tick=Find.TickManager?.TicksGame??-1;if(tick!=lastTick){lastTick=tick;atTick=0;}if(atTick++>=PerTickLimit){skipped++;return;}__state=new Scope{Event="priority",Tick=tick,Map=pawn.MapHeld.uniqueID,Pawn=pawn.thingIDNumber,Before=Rng(),Start="def="+pawn.def?.defName+";pos="+Cell(pawn.Position)+";job="+pawn.CurJob?.def?.defName};}catch{System.Threading.Interlocked.Increment(ref errors);__state=null;}
  }
  static void PriorityEnd(float __result,Scope __state){if(__state==null)return;try{Save(__state,__result.ToString("R",System.Globalization.CultureInfo.InvariantCulture),null);}catch{System.Threading.Interlocked.Increment(ref errors);}}
  static void IdleBegin(Pawn pawn,ref Scope __state) {
   __state=null;if(!installed||!MP.IsInMultiplayer||MP.InInterface||pawn?.MapHeld==null)return;
   try{int tick=Find.TickManager?.TicksGame??-1;if(tick!=lastTick){lastTick=tick;atTick=0;}if(atTick++>=PerTickLimit){skipped++;return;}__state=new Scope{Event="idle",Tick=tick,Map=pawn.MapHeld.uniqueID,Pawn=pawn.thingIDNumber,Before=Rng(),Start="def="+pawn.def?.defName+";pos="+Cell(pawn.Position)+";job="+pawn.CurJob?.def?.defName};}catch{System.Threading.Interlocked.Increment(ref errors);__state=null;}
  }
  static void IdleEnd(Job __result,Scope __state){if(__state==null)return;try{Save(__state,JobInfo(__result),null);}catch{System.Threading.Interlocked.Increment(ref errors);}}
  static Exception IdleFinish(Exception __exception,Scope __state){if(__exception!=null&&__state!=null)try{Save(__state,"unknown",__exception.GetType().FullName);}catch{System.Threading.Interlocked.Increment(ref errors);}return __exception;}
  static void PhaseBegin(Pawn pawn,ref Phase __state) { __state=default;if(current==null||pawn?.thingIDNumber!=current.Pawn)return;try{__state=new Phase{Valid=true,Before=Rng()};}catch{System.Threading.Interlocked.Increment(ref errors);} }
  static string Worker(JoyGiver giver,MethodBase method)=>(giver?.def?.defName??"?")+"/"+(method.DeclaringType?.FullName??"?");
  static void Bored(JoyKindDef def,bool __result) {if(current==null)return;try{current.Add("bored="+def?.defName+":"+__result+",rng="+Rng());}catch{System.Threading.Interlocked.Increment(ref errors);}}
  static void CanEnd(JoyGiver __instance,MethodBase __originalMethod,bool __result,Phase __state) {if(!__state.Valid||current==null)return;try{current.Add("eligible="+Worker(__instance,__originalMethod)+":"+__result+",rng="+__state.Before+":"+Rng());}catch{System.Threading.Interlocked.Increment(ref errors);}}
  static void ChanceEnd(JoyGiver __instance,MethodBase __originalMethod,float __result,Phase __state) {if(!__state.Valid||current==null)return;try{current.Add("chance="+Worker(__instance,__originalMethod)+":"+__result.ToString("R",System.Globalization.CultureInfo.InvariantCulture)+",rng="+__state.Before+":"+Rng());}catch{System.Threading.Interlocked.Increment(ref errors);}}
  static void AttemptEnd(JoyGiver __instance,MethodBase __originalMethod,Job __result,Phase __state) {if(!__state.Valid||current==null)return;try{current.Add("attempt="+Worker(__instance,__originalMethod)+":"+JobInfo(__result)+",rng="+__state.Before+":"+Rng());}catch{System.Threading.Interlocked.Increment(ref errors);}}
  static void Save(Scope s,string result,string error) {
   var r=new Row{Event=s.Event,Tick=s.Tick,Map=s.Map,Pawn=s.Pawn,Before=s.Before,After=Rng(),Start=s.Start,Result=result,Details=s.Details.ToString(),Omitted=s.Omitted,Error=error};
   lock(gate){r.Seq=total++;rows[next]=r;next=(next+1)%Capacity;if(count<Capacity)count++;}
  }
  static string Clean(string s)=>(s??"-").Replace('\t',' ').Replace('\r',' ').Replace('\n',' ');
  internal static void Write(string dir,string stamp) {
   if(!installed)return;
   lock(gate)using(var w=new StreamWriter(Path.Combine(dir,"JoySelection-"+stamp+".tsv"))){
    w.WriteLine("# DesyncDiagnostics "+Probe.Version+" captured="+total+" retained="+count+" evicted="+(total-count)+" skipped="+skipped+" errors="+errors+" hookCount="+hookCount+" hookFailures="+hookFailures+" perTickLimit="+PerTickLimit+" detailLimit="+DetailLimit);
    w.WriteLine("seq\ttick\tmap\tpawn\tevent\trandBefore\trandAfter\tstart\tresult\tomitted\tdetails\terror");int first=(next-count+Capacity)%Capacity;
    for(int i=0;i<count;i++){var r=rows[(first+i)%Capacity];w.WriteLine(string.Join("\t",new object[]{r.Seq,r.Tick,r.Map,r.Pawn,Clean(r.Event),r.Before,r.After,Clean(r.Start),Clean(r.Result),r.Omitted,Clean(r.Details),Clean(r.Error)}));}
   }
  }
 }
}
