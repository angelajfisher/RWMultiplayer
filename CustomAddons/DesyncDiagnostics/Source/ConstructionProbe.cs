using System;
using System.Collections;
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
 // Narrow, local-only journal for the two pawns and construction objects in #27/#28.
 internal static class ConstructionProbe {
  const string Owner="simone.desyncdiagnostics.construction";
  const int BuilderId=2519413, OtherPawnId=2470264, BlueprintId=2837305, SteelId=2807802;
  const int Capacity=32768, TickCapacity=32768, CheckpointCapacity=4096;
  struct Row { internal long Seq; internal int Tick,Map,Pawn; internal ulong RandBefore,RandAfter; internal string Event,Before,After,Error; }
  struct State { internal bool Valid,Scope; internal int Tick,Map,Pawn,PreviousMap; internal ulong RandBefore; internal string Event,Before; }
  static readonly Row[] rows=new Row[Capacity], ticks=new Row[TickCapacity];
  static readonly Row[] checkpoints=new Row[CheckpointCapacity];
  static int next,count,tickNext,tickCount,checkpointNext,checkpointCount; static long total,tickTotal,checkpointTotal,errors;
  static bool installed,writing;
  [ThreadStatic] static int scopeDepth;
  [ThreadStatic] static int scopeMap;
  static readonly MethodInfo RandGetter=AccessTools.PropertyGetter(typeof(Rand),"StateCompressed");
  static bool Active => installed&&!writing&&MP.IsInMultiplayer&&!MP.InInterface;
  static int Tick => Find.TickManager?.TicksGame??-1;

  internal static void Install() {
   var h=new Harmony(Owner);
   Hook(h,"RimWorld.JobGiver_Work","TryIssueJobPackage",true);
   Hook(h,"RimWorld.WorkGiver_ConstructDeliverResourcesToBlueprints","HasJobOnThing",true);
   Hook(h,"RimWorld.WorkGiver_ConstructDeliverResourcesToBlueprints","JobOnThing",true);
   Hook(h,"RimWorld.WorkGiver_ConstructDeliverResources","ResourceDeliverJobFor",true);
   Hook(h,"RimWorld.WorkGiver_ConstructDeliverResources","NoReachableResourceFailedThisTick",false);
   Hook(h,"RimWorld.WorkGiver_ConstructDeliverResources","NotifyNoReachableResourceFound",false);
   Hook(h,"RimWorld.WorkGiver_ConstructDeliverResources","ResourceValidator_NewTemp",false);
   Hook(h,"RimWorld.GenConstruct","CanTouchTargetFromValidCell",false);
   Hook(h,"RimWorld.GenConstruct","FirstBlockingThing",false);
   Hook(h,"RimWorld.GenConstruct","CanConstruct",false);
   Hook(h,"RimWorld.GenConstruct","CanGetResources_NewTemp",false);
   Hook(h,"RimWorld.Blueprint","ThingCountNeeded",false);
   Hook(h,"RimWorld.Blueprint_Build","TotalMaterialCost",false);
   Hook(h,"RimWorld.ItemAvailability","ThingsAvailableAnywhere",false);
   Hook(h,"RimWorld.ForbidUtility","IsForbidden",false);
   Hook(h,"Verse.AI.ReservationManager","CanReserve",false);
   Hook(h,"Verse.Reachability","CanReach",false);
   try {
    var method=AccessTools.DeclaredMethod(typeof(Thing),"DoTick");
    if(method==null) throw new MissingMethodException("Thing.DoTick");
    h.Patch(method,prefix:new HarmonyMethod(typeof(ConstructionProbe),nameof(PawnTickBegin)),
     postfix:new HarmonyMethod(typeof(ConstructionProbe),nameof(PawnTickEnd)){priority=Priority.Last});
   } catch(Exception ex) { Log.Warning("[DesyncDiagnostics] tracked pawn tick hook failed: "+ex); }
   installed=true;
   Log.Message("[DesyncDiagnostics] "+Probe.Version+" construction and tracked pawn journals installed; builder="+BuilderId+" pawn="+OtherPawnId+".");
  }

  static void Hook(Harmony h,string typeName,string methodName,bool root) {
   var type=AccessTools.TypeByName(typeName);
   if(type==null) { Log.Warning("[DesyncDiagnostics] construction target type unavailable: "+typeName); return; }
   var methods=type.GetMethods(BindingFlags.DeclaredOnly|BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance)
    .Where(m=>m.Name==methodName&&!m.ContainsGenericParameters).ToArray();
   if(methods.Length==0) { Log.Warning("[DesyncDiagnostics] construction target missing: "+typeName+"."+methodName); return; }
   int hooked=0;
   foreach(var method in methods) try {
    h.Patch(method,prefix:new HarmonyMethod(typeof(ConstructionProbe),root?nameof(RootBegin):nameof(ScopedBegin)){priority=Priority.First},
     postfix:new HarmonyMethod(typeof(ConstructionProbe),method.ReturnType==typeof(void)?nameof(EndVoid):nameof(EndResult)){priority=Priority.Last},
     finalizer:new HarmonyMethod(typeof(ConstructionProbe),nameof(Finalizer)){priority=Priority.Last});
    hooked++;
   } catch(Exception ex) { Log.Warning("[DesyncDiagnostics] construction hook failed: "+typeName+"."+methodName+": "+ex.Message); }
   Log.Message("[DesyncDiagnostics] construction hook "+typeName+"."+methodName+": "+hooked+"/"+methods.Length+" installed.");
  }

  static void RootBegin(MethodBase __originalMethod,object __instance,object[] __args,ref State __state) => Begin(__originalMethod,__instance,__args,true,ref __state);
  static void ScopedBegin(MethodBase __originalMethod,object __instance,object[] __args,ref State __state) => Begin(__originalMethod,__instance,__args,false,ref __state);
  static void Begin(MethodBase method,object instance,object[] args,bool root,ref State state) {
   state=default;
   if(!Active) return;
   try {
    Pawn pawn=null; if(args!=null) foreach(var arg in args) if(arg is Pawn p) { pawn=p; break; }
    if(root ? pawn?.thingIDNumber!=BuilderId : scopeDepth==0) return;
    state=new State {Valid=true,Scope=root,Tick=Tick,Map=pawn?.MapHeld?.uniqueID??scopeMap,
     Pawn=pawn?.thingIDNumber??BuilderId,PreviousMap=scopeMap,RandBefore=Rng(),Event=method.DeclaringType.Name+"."+method.Name,Before="this="+Value(instance)+";"+Args(args)+CacheSnapshot(method,instance)};
    if(root) { scopeDepth++; scopeMap=state.Map; }
   } catch { errors++; state=default; }
  }
  static void EndVoid(MethodBase __originalMethod,object __instance,object[] __args,State __state) => End(__originalMethod,__instance,__args,null,__state);
  static void EndResult(MethodBase __originalMethod,object __instance,object[] __args,object __result,State __state) => End(__originalMethod,__instance,__args,__result,__state);
  static void End(MethodBase method,object instance,object[] args,object result,State state) {
   if(!state.Valid) return;
   try { Add(new Row {Tick=state.Tick,Map=state.Map,Pawn=state.Pawn,Event=state.Event,
    RandBefore=state.RandBefore,RandAfter=Rng(),Before=state.Before,After="result="+Value(result)+";this="+Value(instance)+";args="+Args(args)+CacheSnapshot(method,instance)}); } catch { errors++; }
  }
  static Exception Finalizer(Exception __exception,State __state) {
   if(__state.Valid) {
    if(__exception!=null) try { Add(new Row {Tick=__state.Tick,Map=__state.Map,Pawn=__state.Pawn,
     Event=__state.Event+".exception",Before=__state.Before,Error=__exception.GetType().FullName+": "+__exception.Message}); } catch { errors++; }
    if(__state.Scope) { if(scopeDepth>0) scopeDepth--; scopeMap=__state.PreviousMap; }
   }
   return __exception;
  }

  static void PawnTickBegin(Thing __instance,ref State __state) {
   __state=default;
   if(!Active||!(__instance is Pawn pawn)||pawn.thingIDNumber!=OtherPawnId) return;
   try { __state=new State {Valid=true,Tick=Tick,Map=pawn.MapHeld?.uniqueID??0,Pawn=pawn.thingIDNumber,RandBefore=Rng(),Before=Value(pawn)}; }
   catch { errors++; }
  }
  static void PawnTickEnd(Thing __instance,State __state) {
   if(!__state.Valid) return;
   try { AddTick(new Row {Tick=__state.Tick,Map=__state.Map,Pawn=__state.Pawn,Event="pawn.tick",RandBefore=__state.RandBefore,RandAfter=Rng(),Before=__state.Before,After=Value(__instance)}); }
   catch { errors++; }
  }

  internal static void Checkpoint(string phase) {
   if(!installed||writing||Current.Game==null||Find.Maps==null) return;
   try {
    foreach(var map in Find.Maps) {
     var all=map.listerThings?.AllThings; if(all==null) continue;
     foreach(int id in new[]{BuilderId,OtherPawnId,BlueprintId,SteelId}) {
      Thing found=null; for(int i=0;i<all.Count;i++) if(all[i].thingIDNumber==id) { found=all[i]; break; }
      AddCheckpoint(new Row {Tick=Tick,Map=map.uniqueID,Pawn=id,Event="checkpoint."+phase,Before=Value(found)});
     }
     var builder=all.FirstOrDefault(t=>t.thingIDNumber==BuilderId) as Pawn;
     if(builder==null) continue;
     int emitted=0,matched=0;
     foreach(var thing in all) {
      if(!(thing is Blueprint)&&thing.def?.defName!="Steel") continue;
      if((thing.Position-builder.Position).LengthHorizontalSquared>10000) continue;
      matched++; if(emitted>=256) continue;
      AddCheckpoint(new Row {Tick=Tick,Map=map.uniqueID,Pawn=BuilderId,Event="checkpoint.nearby."+phase,Before=Value(thing)}); emitted++;
     }
     AddCheckpoint(new Row {Tick=Tick,Map=map.uniqueID,Pawn=BuilderId,Event="checkpoint.nearby.summary."+phase,Before="matched="+matched+";recorded="+emitted+";radius=100"});
    }
   } catch(Exception ex) { errors++; Log.Warning("[DesyncDiagnostics] construction checkpoint failed: "+ex); }
  }

  static string Args(object[] args) {
   if(args==null) return "-";
   var parts=new string[args.Length]; for(int i=0;i<args.Length;i++) parts[i]="a"+i+"="+Value(args[i]);
   return Limit(string.Join(";",parts),3000);
  }
  static string CacheSnapshot(MethodBase method,object instance) {
   try {
    if(method.DeclaringType?.FullName=="RimWorld.ItemAvailability"&&method.Name=="ThingsAvailableAnywhere") {
     var dict=AccessTools.Field(method.DeclaringType,"cachedResults")?.GetValue(instance) as IDictionary;
     if(dict==null) return ";availabilityCache=unavailable";
     var items=new List<string>(); int seen=0;
     foreach(DictionaryEntry entry in dict) { if(seen++<128) items.Add(entry.Key+":"+entry.Value); }
     return ";availabilityCacheCount="+dict.Count+";entries="+string.Join(",",items)+(seen>128?",...":"");
    }
    if(method.DeclaringType?.FullName=="RimWorld.WorkGiver_ConstructDeliverResources"&&
       (method.Name=="NoReachableResourceFailedThisTick"||method.Name=="NotifyNoReachableResourceFound")) {
     var type=method.DeclaringType;
     var cache=AccessTools.Field(type,"noReachableResourceCache")?.GetValue(null) as IEnumerable;
     var cacheTick=AccessTools.Field(type,"noReachableResourceCacheTick")?.GetValue(null);
     if(cache==null) return ";noReachableCache=unavailable";
     var entries=new List<string>(); int seen=0;
     foreach(var entry in cache) {
      if(entry==null) continue;
      if(seen++>=128) continue;
      var et=entry.GetType();
      entries.Add("pawn="+AccessTools.Field(et,"pawnId")?.GetValue(entry)+
       ":need="+(AccessTools.Field(et,"need")?.GetValue(entry) as Def)?.defName+
       ":forced="+AccessTools.Field(et,"forced")?.GetValue(entry));
     }
     return ";noReachableCacheTick="+cacheTick+";count="+seen+";entries="+string.Join("|",entries)+(seen>128?"|...":"");
    }
   } catch { errors++; return ";cacheRead=error"; }
   return "";
  }
  static string Value(object value) {
   if(value==null) return "null";
   if(value is Pawn pawn) return "Pawn#"+pawn.thingIDNumber+"@m"+(pawn.MapHeld?.uniqueID??0)+":"+pawn.Position.x+","+pawn.Position.z+
    ":f"+(pawn.Faction?.loadID??0)+":job="+JobInfo(pawn.CurJob)+":carry="+ThingInfo(pawn.carryTracker?.CarriedThing);
   if(value is Thing thing) return ThingInfo(thing);
   if(value is Job job) return JobInfo(job);
   if(value is LocalTargetInfo target) return Target(target);
   if(value is IntVec3 cell) return "cell="+cell.x+","+cell.z;
   if(value is Def def) return def.GetType().Name+":"+def.defName;
   if(value is bool flag) return flag?"true":"false";
   var type=value.GetType();
   if(type.IsEnum||type.IsPrimitive) return Convert.ToString(value,CultureInfo.InvariantCulture);
   if(type.Name=="ThinkResult") {
    foreach(var field in type.GetFields(BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic))
     if(typeof(Job).IsAssignableFrom(field.FieldType)) return "ThinkResult:"+JobInfo(field.GetValue(value) as Job);
   }
   if(type.Name=="ThingDefCountClass") {
    var defField=AccessTools.Field(type,"thingDef"); var countField=AccessTools.Field(type,"count");
    return "need="+(defField?.GetValue(value) as Def)?.defName+":"+countField?.GetValue(value);
   }
   if(value is IList list&&list.Count>0&&list[0]?.GetType().Name=="ThingDefCountClass") {
    var entries=new List<string>(); for(int i=0;i<list.Count&&i<32;i++) entries.Add(Value(list[i]));
    return "materials["+list.Count+"]{"+string.Join("|",entries)+(list.Count>32?"|...":"")+"}";
   }
   return type.FullName;
  }
  static string ThingInfo(Thing thing) => thing==null?"null":"Thing#"+thing.thingIDNumber+":"+thing.def?.defName+
   "@m"+(thing.MapHeld?.uniqueID??0)+":"+thing.Position.x+","+thing.Position.z+":f"+(thing.Faction?.loadID??0)+
   ":stack="+thing.stackCount+":spawn="+thing.Spawned+":destroyed="+thing.Destroyed+":stuff="+thing.Stuff?.defName;
  static string Target(LocalTargetInfo t) => t.HasThing?ThingInfo(t.Thing):t.IsValid?"cell="+t.Cell.x+","+t.Cell.z:"invalid";
  static string JobInfo(Job job) => job==null?"null":"Job#"+job.loadID+":"+job.def?.defName+":a="+Target(job.targetA)+":b="+Target(job.targetB)+":c="+Target(job.targetC)+":count="+job.count;
  static string Limit(string s,int max) => s!=null&&s.Length>max?s.Substring(0,max)+"…":s;
  static ulong Rng() => RandGetter==null?0:(ulong)RandGetter.Invoke(null,null);
  static string Clean(string s) => (s??"-").Replace('\t',' ').Replace('\r',' ').Replace('\n',' ');
  static void Add(Row row) { row.Seq=total++; rows[next]=row; next=(next+1)%Capacity; if(count<Capacity) count++; }
  static void AddTick(Row row) { row.Seq=tickTotal++; ticks[tickNext]=row; tickNext=(tickNext+1)%TickCapacity; if(tickCount<TickCapacity) tickCount++; }
  static void AddCheckpoint(Row row) { row.Seq=checkpointTotal++; checkpoints[checkpointNext]=row; checkpointNext=(checkpointNext+1)%CheckpointCapacity; if(checkpointCount<CheckpointCapacity) checkpointCount++; }

  internal static void Write(string dir,string stamp) {
   if(!installed||writing) return;
   writing=true;
   try { WriteRows(Path.Combine(dir,"ConstructionEvents-"+stamp+".tsv"),rows,next,count,total);
    WriteRows(Path.Combine(dir,"TrackedPawnTicks-"+stamp+".tsv"),ticks,tickNext,tickCount,tickTotal);
    WriteRows(Path.Combine(dir,"ConstructionCheckpoints-"+stamp+".tsv"),checkpoints,checkpointNext,checkpointCount,checkpointTotal); }
   catch(Exception ex) { Log.Warning("[DesyncDiagnostics] construction journal dump failed: "+ex); }
   finally { writing=false; }
  }
  static void WriteRows(string path,Row[] data,int nextIndex,int retained,long captured) {
   using(var w=new StreamWriter(path)) {
    w.WriteLine("# DesyncDiagnostics "+Probe.Version+" captured="+captured+" retained="+retained+" evicted="+(captured-retained)+" errors="+errors);
    w.WriteLine("seq\ttick\tmap\tpawn\tevent\trandBefore\trandAfter\tbefore\tafter\terror");
    int first=(nextIndex-retained+data.Length)%data.Length;
    for(int i=0;i<retained;i++) { var r=data[(first+i)%data.Length];
     w.WriteLine(string.Join("\t",new object[]{r.Seq,r.Tick,r.Map,r.Pawn,Clean(r.Event),r.RandBefore,r.RandAfter,Clean(r.Before),Clean(r.After),Clean(r.Error)})); }
   }
  }
 }
}
