using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Multiplayer.API;
using RimWorld;
using Verse;
using Verse.AI;

namespace DesyncDiagnostics {
 // Captures existing calls for any pawn currently reading.
 internal static class ReadingProbe {
  const string Owner="simone.desyncdiagnostics.reading";
  const int Capacity=32768;
  struct Row { internal long Seq; internal int Tick,Map,Pawn; internal ulong Before,After; internal string Event,Inputs,BeforeState,AfterState,Error; }
  struct State { internal bool Valid; internal int Tick,Map; internal ulong Rng; internal string Event,Inputs,BeforeState; internal Pawn Pawn; }
  static readonly Row[] events=new Row[Capacity], pawnTicks=new Row[Capacity];
  static readonly MethodInfo RandGetter=AccessTools.PropertyGetter(typeof(Rand),"StateCompressed");
  static readonly FieldInfo ToilIndex=AccessTools.Field(typeof(JobDriver),"curToilIndex");
  static int next,count,tickNext,tickCount; static long total,tickTotal,errors;
  static bool installed,writing;
  static bool Active => installed&&!writing&&MP.IsInMultiplayer&&!MP.InInterface;
  static ulong Rng() => (ulong)RandGetter.Invoke(null,null);
  static int Tick => Find.TickManager?.TicksGame??-1;

  internal static void Install() {
   var harmony=new Harmony(Owner);
   if(RandGetter==null) { Log.Warning("[DesyncDiagnostics] reading probe unavailable: Rand.StateCompressed missing."); return; }
   Hook(harmony,AccessTools.DeclaredMethod(typeof(Thing),"DoTick"),"reader.tick",true);
   Hook(harmony,AccessTools.DeclaredMethod(typeof(JobDriver),"DriverTick"),"driver.tick",false);
   Hook(harmony,AccessTools.DeclaredMethod(typeof(JobDriver),"DriverTickInterval"),"driver.interval",false);
   var callbacks=typeof(JobDriver_Reading).GetMethods(BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.DeclaredOnly)
    .Where(m=>m.Name.StartsWith("<ReadBook>b__",StringComparison.Ordinal)&&m.ReturnType==typeof(void)&&
     m.GetParameters().Length==1&&m.GetParameters()[0].ParameterType==typeof(int)).ToArray();
   if(callbacks.Length!=1) Log.Warning("[DesyncDiagnostics] reading toil callback: expected 1, found "+callbacks.Length+".");
   else Hook(harmony,callbacks[0],"reading.toil",false);
   Hook(harmony,AccessTools.DeclaredMethod(typeof(Book),"OnBookReadTick"),"book.read",false);
   BookSelectionProbe.Install();

   int outcomes=0;
   foreach(var assembly in AppDomain.CurrentDomain.GetAssemblies()) {
    if(assembly.IsDynamic) continue;
    Type[] types;
    try { types=assembly.GetTypes(); }
    catch(ReflectionTypeLoadException ex) { types=ex.Types.Where(t=>t!=null).ToArray(); }
    catch(Exception ex) { Log.Warning("[DesyncDiagnostics] reading outcomes could not inspect "+assembly.GetName().Name+": "+ex.GetType().Name); continue; }
    foreach(var type in types) try {
     if(type==null||!typeof(ReadingOutcomeDoer).IsAssignableFrom(type)||type.ContainsGenericParameters) continue;
     var method=type.GetMethod("OnReadingTick",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.DeclaredOnly,null,new[]{typeof(Pawn),typeof(float)},null);
     if(method!=null&&Hook(harmony,method,"book.outcome",false)) outcomes++;
    } catch(Exception ex) { Log.Warning("[DesyncDiagnostics] reading outcome inspection failed for "+type?.FullName+": "+ex.GetType().Name); }
   }
   installed=true;
   Log.Message("[DesyncDiagnostics] "+Probe.Version+" reading probe installed for all readers; outcome implementations="+outcomes+".");
  }

  static bool Hook(Harmony harmony,MethodInfo method,string kind,bool tick) {
   if(method==null) { Log.Warning("[DesyncDiagnostics] reading probe target missing: "+kind); return false; }
   try {
    harmony.Patch(method,prefix:new HarmonyMethod(typeof(ReadingProbe),tick?nameof(TickBegin):nameof(Begin)){priority=Priority.First},
     postfix:new HarmonyMethod(typeof(ReadingProbe),tick?nameof(TickEnd):nameof(End)){priority=Priority.Last},
     finalizer:new HarmonyMethod(typeof(ReadingProbe),nameof(Finalizer)){priority=Priority.Last});
    Log.Message("[DesyncDiagnostics] reading hook "+kind+": "+method.DeclaringType.FullName+"."+method.Name);
    return true;
   } catch(Exception ex) { Log.Warning("[DesyncDiagnostics] reading hook failed: "+kind+" "+method.DeclaringType.FullName+"."+method.Name+": "+ex); return false; }
  }
  static Pawn PawnFor(object instance,object[] args) {
   if(instance is Pawn p) return p;
   if(instance is JobDriver driver) return driver.pawn;
   if(args!=null) foreach(var arg in args) if(arg is Pawn pawn) return pawn;
   return null;
  }
  static string EventName(MethodBase method) {
   if(method.DeclaringType==typeof(Thing)) return "reader.tick";
   if(method.DeclaringType==typeof(Book)) return "book.read";
   if(typeof(ReadingOutcomeDoer).IsAssignableFrom(method.DeclaringType)) return "book.outcome."+method.DeclaringType.FullName;
   if(method.DeclaringType==typeof(JobDriver_Reading)) return "reading.toil";
   return "driver."+method.Name;
  }
  static void TickBegin(MethodBase __originalMethod,object __instance,object[] __args,ref State __state) => BeginCore(__originalMethod,__instance,__args,ref __state);
  static void Begin(MethodBase __originalMethod,object __instance,object[] __args,ref State __state) => BeginCore(__originalMethod,__instance,__args,ref __state);
  static void BeginCore(MethodBase method,object instance,object[] args,ref State state) {
   state=default;
   if(!Active) return;
   try {
    var pawn=PawnFor(instance,args); if(pawn==null) return;
    if((instance is Thing || instance is JobDriver) && !(pawn.jobs?.curDriver is JobDriver_Reading)) return;
    state=new State {Valid=true,Tick=Tick,Map=pawn.MapHeld?.uniqueID??0,Pawn=pawn,Rng=Rng(),
     Event=EventName(method),Inputs=Inputs(args),BeforeState=Snapshot(pawn)};
   } catch { errors++; state=default; }
  }
  static void TickEnd(State __state) => EndCore(__state,true);
  static void End(State __state) => EndCore(__state,false);
  static void EndCore(State state,bool tick) {
   if(!state.Valid) return;
   try {
    var row=new Row {Tick=state.Tick,Map=state.Map,Pawn=state.Pawn.thingIDNumber,Event=state.Event,Before=state.Rng,After=Rng(),
     Inputs=state.Inputs,BeforeState=state.BeforeState,AfterState=Snapshot(state.Pawn)};
    if(tick) AddTick(row); else Add(row);
   } catch { errors++; }
  }
  static Exception Finalizer(Exception __exception,State __state) {
   if(__state.Valid&&__exception!=null) try {
    Add(new Row {Tick=__state.Tick,Map=__state.Map,Pawn=__state.Pawn?.thingIDNumber??0,Event=__state.Event+".exception",Before=__state.Rng,
     Inputs=__state.Inputs,BeforeState=__state.BeforeState,Error=__exception.GetType().FullName+": "+__exception.Message});
   } catch { errors++; }
   return __exception;
  }

  static string Snapshot(Pawn pawn) {
   if(pawn==null) return "pawn=null";
   var job=pawn.CurJob; var driver=pawn.jobs?.curDriver;
   var targetA=job==null?default(LocalTargetInfo):job.targetA;
   var targetB=job==null?default(LocalTargetInfo):job.targetB;
   return "pawn="+pawn.thingIDNumber+";map="+(pawn.MapHeld?.uniqueID??0)+";pos="+pawn.Position.x+","+pawn.Position.z+
    ";rotation="+pawn.Rotation.AsInt+";job="+(job?.def?.defName??"null")+";jobId="+(job?.loadID??0)+
    ";targetA="+(job==null?"no-job":Target(targetA))+";targetB="+(job==null?"no-job":Target(targetB))+";driver="+(driver?.GetType().FullName??"null")+
    ";toil="+(driver==null?"null":ToilIndex?.GetValue(driver)?.ToString()??"unknown")+
    ";toilTicksLeft="+(driver?.ticksLeftThisToil.ToString(CultureInfo.InvariantCulture)??"null");
  }
  static string Target(LocalTargetInfo target) {
   if(target.HasThing) {
    var thing=target.Thing;
    return (thing.def?.defName??"?")+"#"+thing.thingIDNumber+"@m"+(thing.MapHeld?.uniqueID??0)+":"+thing.Position.x+","+thing.Position.z+
     ":spawned="+thing.Spawned+":destroyed="+thing.Destroyed;
   }
   return target.IsValid?"cell="+target.Cell.x+","+target.Cell.z:"invalid";
  }
  static string Inputs(object[] args) {
   if(args==null) return "-";
   var parts=new List<string>();
   for(int i=0;i<args.Length;i++) {
    var arg=args[i];
    if(arg is Pawn p) parts.Add("a"+i+"=Pawn#"+p.thingIDNumber);
    else if(arg is float value) parts.Add("a"+i+"="+value.ToString("R",CultureInfo.InvariantCulture));
    else if(arg is int number) parts.Add("a"+i+"="+number.ToString(CultureInfo.InvariantCulture));
    else parts.Add("a"+i+"="+(arg?.GetType().FullName??"null"));
   }
   return string.Join(";",parts);
  }
  static void Add(Row row) { row.Seq=total++; events[next]=row; next=(next+1)%Capacity; if(count<Capacity) count++; }
  static void AddTick(Row row) { row.Seq=tickTotal++; pawnTicks[tickNext]=row; tickNext=(tickNext+1)%Capacity; if(tickCount<Capacity) tickCount++; }
  static string Clean(string value) => (value??"-").Replace('\t',' ').Replace('\r',' ').Replace('\n',' ');
  internal static void Write(string dir,string stamp) {
   if(!installed||writing) return;
   writing=true;
   try {
    WriteRows(Path.Combine(dir,"ReadingEvents-"+stamp+".tsv"),events,next,count,total);
    WriteRows(Path.Combine(dir,"ReadingPawnTicks-"+stamp+".tsv"),pawnTicks,tickNext,tickCount,tickTotal);
    BookSelectionProbe.Write(dir,stamp);
   } catch(Exception ex) { Log.Warning("[DesyncDiagnostics] reading journal dump failed: "+ex); }
   finally { writing=false; }
  }
  static void WriteRows(string path,Row[] data,int nextIndex,int retained,long captured) {
   using(var w=new StreamWriter(path)) {
    w.WriteLine("# DesyncDiagnostics "+Probe.Version+" captured="+captured+" retained="+retained+" evicted="+(captured-retained)+" errors="+errors);
    w.WriteLine("seq\ttick\tmap\tpawn\tevent\trandBefore\trandAfter\tinputs\tbefore\tafter\terror");
    int first=(nextIndex-retained+data.Length)%data.Length;
    for(int i=0;i<retained;i++) {
     var r=data[(first+i)%data.Length];
     w.WriteLine(string.Join("\t",new object[]{r.Seq,r.Tick,r.Map,r.Pawn,Clean(r.Event),r.Before,r.After,Clean(r.Inputs),Clean(r.BeforeState),Clean(r.AfterState),Clean(r.Error)}));
    }
   }
  }
 }
}
