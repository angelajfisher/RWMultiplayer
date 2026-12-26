using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using HarmonyLib;
using Multiplayer.API;
using RimWorld;
using Verse;
using Verse.AI;

namespace DesyncDiagnostics {
 // Observe existing job transitions; never repeat game checks.
 internal static class JobTransitionProbe {
  const int Capacity=8192, PerTickLimit=128, StackLimit=4096;
  struct Row { internal long Seq; internal int Tick,Map,Pawn; internal bool Interface; internal string Event,Detail,Stack; }
  static readonly Row[] rows=new Row[Capacity]; static readonly object gate=new object();
  static int next,count,lastTick=int.MinValue,atTick; static long total,skipped,errors,truncated; static bool installed;
  static readonly FieldInfo pawnField=AccessTools.Field(typeof(Pawn_JobTracker),"pawn");
  internal static void Install() {
   var h=new Harmony("simone.desyncdiagnostics.jobtransition");
   try {
    var start=AccessTools.DeclaredMethod(typeof(Pawn_JobTracker),"StartJob");
    var end=AccessTools.DeclaredMethod(typeof(Pawn_JobTracker),"EndCurrentJob");
    if(start==null||end==null||pawnField==null) throw new MissingMethodException("job transition hooks");
    h.Patch(start,prefix:new HarmonyMethod(typeof(JobTransitionProbe),nameof(Start)){priority=Priority.Last});
    h.Patch(end,prefix:new HarmonyMethod(typeof(JobTransitionProbe),nameof(End)){priority=Priority.Last});
    installed=true; Log.Message("[DesyncDiagnostics] "+Probe.Version+" job transition journal installed.");
   } catch(Exception ex) { h.UnpatchAll(h.Id); Log.Warning("[DesyncDiagnostics] job transition journal unavailable: "+ex); }
  }
  static string JobInfo(Job j) => j==null?"null":(j.def?.defName??"?")+"#"+j.loadID+";targetA="+j.targetA+";forced="+j.playerForced+";rest="+j.restUntilHealed;
  static void Start(Pawn_JobTracker __instance,Job newJob,JobCondition lastJobEndCondition,ThinkNode jobGiver,bool fromQueue) {
   if(!installed||!MP.IsInMultiplayer) return;
   try { var p=(Pawn)pawnField.GetValue(__instance); Record(p,"job.start","old="+JobInfo(__instance.curJob)+";new="+JobInfo(newJob)+";condition="+lastJobEndCondition+";giver="+jobGiver?.GetType().FullName+";fromQueue="+fromQueue+";queue="+__instance.jobQueue.Count,true); }
   catch { System.Threading.Interlocked.Increment(ref errors); }
  }
  static void End(Pawn_JobTracker __instance,JobCondition condition,bool startNewJob) {
   if(!installed||!MP.IsInMultiplayer) return;
   try { var p=(Pawn)pawnField.GetValue(__instance); Record(p,"job.end","job="+JobInfo(__instance.curJob)+";condition="+condition+";startNew="+startNewJob+";queue="+__instance.jobQueue.Count,true); }
   catch { System.Threading.Interlocked.Increment(ref errors); }
  }
  static void Record(Pawn p,string kind,string detail,bool stack) {
   if(p?.MapHeld==null) return; int tick=Find.TickManager?.TicksGame??-1;
   lock(gate) {
    if(lastTick!=tick) { lastTick=tick; atTick=0; }
    if(atTick++>=PerTickLimit) { skipped++; return; }
    string frames=stack?new StackTrace(2,false).ToString():"-";
    if(frames.Length>StackLimit) { frames=frames.Substring(0,StackLimit); truncated++; }
    rows[next]=new Row {Seq=total++,Tick=tick,Map=p.MapHeld.uniqueID,Pawn=p.thingIDNumber,Interface=MP.InInterface,Event=kind,Detail=detail,Stack=frames};
    next=(next+1)%Capacity; if(count<Capacity) count++;
   }
  }
  static string Clean(string s)=>(s??"-").Replace('\t',' ').Replace('\r',' ').Replace('\n','|');
  internal static void Write(string dir,string stamp) {
   if(!installed) return;
   lock(gate) using(var w=new StreamWriter(Path.Combine(dir,"JobTransitions-"+stamp+".tsv"))) {
    w.WriteLine("# DesyncDiagnostics "+Probe.Version+" captured="+total+" retained="+count+" evicted="+(total-count)+" skipped="+skipped+" errors="+errors+" truncated="+truncated+" perTickLimit="+PerTickLimit+" stackLimit="+StackLimit);
    w.WriteLine("seq\ttick\tmap\tpawn\tinterface\tevent\tdetail\tstack");
    int first=(next-count+Capacity)%Capacity;
    for(int i=0;i<count;i++) { var r=rows[(first+i)%Capacity]; w.WriteLine(string.Join("\t",new object[]{r.Seq,r.Tick,r.Map,r.Pawn,r.Interface,Clean(r.Event),Clean(r.Detail),Clean(r.Stack)})); }
   }
  }
 }
}
