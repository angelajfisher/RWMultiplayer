using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using HarmonyLib;
using Multiplayer.API;
using Verse;
using Verse.AI;

namespace DesyncDiagnostics {
 // Captures existing ticks and RNG calls; never evaluates combat or draws random values.
 internal static class CombatProbe {
  const string Owner="simone.desyncdiagnostics.combat";
  const int Capacity=32768;
  struct Row { internal long Seq; internal int Tick,Map,Thing; internal ulong Before,After; internal string Event,Detail,Stack; }
  struct TickState { internal bool Valid,Acid; internal Thing Thing; internal int Tick,Map,Id; internal ulong Before; internal string Detail; }
  static readonly Row[] rows=new Row[Capacity];
  static readonly MethodInfo RandState=AccessTools.PropertyGetter(typeof(Rand),"StateCompressed");
  static int next,count; static long total,errors; static bool installed,writing;
  [ThreadStatic] static int acidDepth;
  [ThreadStatic] static int acidId,acidMap,acidTick;
  static bool Active => installed&&!writing&&MP.IsInMultiplayer&&!MP.InInterface;
  static ulong Rng() => (ulong)RandState.Invoke(null,null);
  static int Tick => Find.TickManager?.TicksGame??-1;
  static bool Spike(Thing t) {
   var name=t?.def?.defName;
   return name!=null&&(name.IndexOf("spike",StringComparison.OrdinalIgnoreCase)>=0 || name.IndexOf("fleshbeast",StringComparison.OrdinalIgnoreCase)>=0);
  }
  internal static void Install() {
   var h=new Harmony(Owner);
   try {
    if(RandState==null) throw new MissingMemberException("Rand.StateCompressed");
    var tick=AccessTools.DeclaredMethod(typeof(Thing),"DoTick");
    if(tick==null) throw new MissingMethodException("Thing.DoTick");
    h.Patch(tick,prefix:new HarmonyMethod(typeof(CombatProbe),nameof(Begin)){priority=Priority.First},
     postfix:new HarmonyMethod(typeof(CombatProbe),nameof(End)){priority=Priority.Last},
     finalizer:new HarmonyMethod(typeof(CombatProbe),nameof(Finalizer)){priority=Priority.Last});
    foreach(var property in new[]{"Int","Value"}) {
     var method=AccessTools.PropertyGetter(typeof(Rand),property);
     if(method==null) { Log.Warning("[DesyncDiagnostics] combat RNG hook missing: Rand."+property); continue; }
     h.Patch(method,prefix:new HarmonyMethod(typeof(CombatProbe),nameof(RandomBegin)){priority=Priority.First},
      postfix:new HarmonyMethod(typeof(CombatProbe),nameof(RandomEnd)){priority=Priority.Last});
    }
    installed=true;
    Log.Message("[DesyncDiagnostics] "+Probe.Version+" acid projectile RNG and spike/flyer tick journal installed.");
   } catch(Exception ex) { h.UnpatchAll(Owner); Log.Warning("[DesyncDiagnostics] combat probe disabled: "+ex); }
  }
  static void Begin(Thing __instance,ref TickState __state) {
   __state=default;
   if(!Active||__instance==null) return;
   bool acid=__instance.def?.defName=="Proj_Acid";
   if(!acid&&!Spike(__instance)) return;
   try {
    __state=new TickState {Valid=true,Acid=acid,Thing=__instance,Id=__instance.thingIDNumber,
     Map=__instance.MapHeld?.uniqueID??0,Tick=Tick,Before=Rng(),Detail=Snapshot(__instance)};
    if(acid) { acidDepth++; acidId=__state.Id; acidMap=__state.Map; acidTick=__state.Tick; }
   } catch { errors++; __state=default; }
  }
  static void End(TickState __state) {
   if(!__state.Valid) return;
   try { Add(new Row {Tick=__state.Tick,Map=__state.Map,Thing=__state.Id,Event=__state.Acid?"acid.tick":"spike.tick",
    Before=__state.Before,After=Rng(),Detail="before="+__state.Detail+";after="+Snapshot(__state.Thing)}); }
   catch { errors++; }
  }
  static Exception Finalizer(Exception __exception,TickState __state) {
   if(__state.Valid&&__exception!=null) try { Add(new Row {Tick=__state.Tick,Map=__state.Map,Thing=__state.Id,
    Event="tick.exception",Before=__state.Before,Detail=__exception.GetType().FullName+": "+__exception.Message}); } catch { errors++; }
   if(__state.Valid&&__state.Acid&&acidDepth>0) acidDepth--;
   return __exception;
  }
  static void RandomBegin(ref ulong __state) {
   __state=0; if(acidDepth<=0||!Active) return;
   try { __state=Rng(); } catch { errors++; }
  }
  static void RandomEnd(MethodBase __originalMethod,ulong __state) {
   if(acidDepth<=0||!Active) return;
   try { Add(new Row {Tick=acidTick,Map=acidMap,Thing=acidId,Event="acid.rand."+__originalMethod.Name,
    Before=__state,After=Rng(),Stack=Stack()}); } catch { errors++; }
  }
  static string Stack() {
   var frames=new StackTrace(2,false).GetFrames(); var names=new List<string>();
   if(frames!=null) foreach(var f in frames) {
    var m=f.GetMethod(); if(m==null||m.DeclaringType==typeof(CombatProbe)) continue;
    names.Add((m.DeclaringType?.FullName??"?")+"."+m.Name); if(names.Count>=18) break;
   }
   return string.Join(" <- ",names);
  }
  static string Snapshot(Thing t) {
   if(t==null) return "null";
   var pawn=t as Pawn; var job=pawn?.CurJob;
   var holder=t.ParentHolder;
   return "def="+t.def?.defName+";pos="+t.PositionHeld.x+","+t.PositionHeld.z+";spawned="+t.Spawned+
    ";destroyed="+t.Destroyed+";holder="+(holder?.GetType().FullName??"null")+
    ";faction="+(t.Faction?.loadID??0)+";job="+(job?.def?.defName??"null")+";jobId="+(job?.loadID??0)+
    ";jobA="+(job==null?"-":Target(job.targetA))+";jobB="+(job==null?"-":Target(job.targetB));
  }
  static string Target(LocalTargetInfo target) => target.HasThing?(target.Thing.def?.defName??"?")+"#"+target.Thing.thingIDNumber:
   target.IsValid?"cell="+target.Cell.x+","+target.Cell.z:"invalid";
  static void Add(Row r) { r.Seq=total++; rows[next]=r; next=(next+1)%Capacity; if(count<Capacity) count++; }
  static string Clean(string s) => (s??"-").Replace('\t',' ').Replace('\r',' ').Replace('\n',' ');
  internal static void Write(string dir,string stamp) {
   if(!installed||writing) return; writing=true;
   try {
    using(var w=new StreamWriter(Path.Combine(dir,"CombatEvents-"+stamp+".tsv"))) {
     w.WriteLine("# DesyncDiagnostics "+Probe.Version+" captured="+total+" retained="+count+" evicted="+(total-count)+" errors="+errors);
     w.WriteLine("seq\ttick\tmap\tthing\tevent\trandBefore\trandAfter\tdetail\tstack");
     int start=(next-count+Capacity)%Capacity;
     for(int i=0;i<count;i++) { var r=rows[(start+i)%Capacity]; w.WriteLine(string.Join("\t",new object[]{r.Seq,r.Tick,r.Map,r.Thing,Clean(r.Event),r.Before,r.After,Clean(r.Detail),Clean(r.Stack)})); }
    }
   } catch(Exception ex) { Log.Warning("[DesyncDiagnostics] combat journal dump failed: "+ex); }
   finally { writing=false; }
  }
 }
}
