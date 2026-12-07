using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Multiplayer.API;
using UnityEngine;
using Verse;

namespace DesyncDiagnostics {
 // Read-only, bounded capture of projectile state and the decisions that can
 // turn one shared RNG stream into different calls on the two peers.
 internal static class ProjectileProbe {
  const string Owner="simone.desyncdiagnostics.projectiles";
  const int Capacity=131072;
  struct Row {
   internal int Map,Tick,Id,Launcher,Before,After,X,Z,CellX,CellZ;
   internal float OriginX,OriginZ,DestX,DestZ;
   internal ulong RandBefore,RandAfter;
   internal bool Interface,Result,Destroyed;
   internal string Event,Def,Detail;
  }
  internal struct State {
   internal bool Valid,Interface;
   internal int Map,Tick,Before,X,Z;
   internal ulong Rand;
   internal string Detail;
  }
  static readonly Row[] rows=new Row[Capacity];
  static readonly MethodInfo randGetter=AccessTools.PropertyGetter(typeof(Rand),"StateCompressed");
  static readonly FieldInfo originField=AccessTools.Field(typeof(Projectile),"origin");
  static readonly FieldInfo destField=AccessTools.Field(typeof(Projectile),"destination");
  static readonly FieldInfo ticksField=AccessTools.Field(typeof(Projectile),"ticksToImpact");
  static readonly FieldInfo launcherField=AccessTools.Field(typeof(Projectile),"launcher");
  static readonly FieldInfo drawerField=AccessTools.Field(typeof(Pawn),"drawer");
  static readonly FieldInfo jitterField=AccessTools.Field(typeof(Pawn_DrawTracker),"jitterer");
  static readonly FieldInfo leanField=AccessTools.Field(typeof(Pawn_DrawTracker),"leaner");
  static readonly PropertyInfo startingTicksProp=AccessTools.Property(typeof(Projectile),"StartingTicksToImpact");
  static readonly FieldInfo startingTicksField=AccessTools.Field(typeof(Projectile),"StartingTicksToImpact");
  static int next,count,errors;
  static long total;
  static bool installed,dumping;
  static bool Active => installed&&!dumping&&MP.IsInMultiplayer;
  static int Tick => Find.TickManager?.TicksGame??-1;
  static ulong RandState() => (ulong)randGetter.Invoke(null,null);
  static int Ticks(Projectile p) => (int)ticksField.GetValue(p);
  static Vector3 Origin(Projectile p) => (Vector3)originField.GetValue(p);
  static Vector3 Destination(Projectile p) => (Vector3)destField.GetValue(p);
  static Thing Launcher(Projectile p) => launcherField.GetValue(p) as Thing;
  static string Float(float value) => value.ToString("R",CultureInfo.InvariantCulture);
  static string Vec(Vector3 value) => Float(value.x)+","+Float(value.y)+","+Float(value.z);
  static string Clean(string value)=>(value??"-").Replace('\t',' ').Replace('\r',' ').Replace('\n',' ');
  static void Add(Row row) { rows[next]=row; next=(next+1)%Capacity; if(count<Capacity) count++; total++; }

  internal static void Install() {
   var harmony=new Harmony(Owner);
   try {
    if(randGetter==null||originField==null||destField==null||ticksField==null||launcherField==null)
     throw new MissingMemberException("Projectile state or Rand.StateCompressed");
    var launch=typeof(Projectile).GetMethods(BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance)
     .SingleOrDefault(m=>m.Name=="Launch"&&m.GetParameters().Length>=5&&m.GetParameters()[1].ParameterType==typeof(Vector3));
    Hook(harmony,launch,nameof(LaunchBegin),nameof(LaunchEnd));
    Hook(harmony,AccessTools.Method(typeof(Projectile),"TickInterval",new[]{typeof(int)}),nameof(TickBegin),nameof(TickEnd));
    Hook(harmony,AccessTools.Method(typeof(Projectile),"CheckForFreeIntercept",new[]{typeof(IntVec3)}),nameof(CellBegin),nameof(CellEnd));
    Hook(harmony,AccessTools.Method(typeof(Projectile),"CheckForFreeInterceptBetween",new[]{typeof(Vector3),typeof(Vector3)}),nameof(BetweenBegin),nameof(BetweenEnd));
    Hook(harmony,AccessTools.Method(typeof(Projectile),"ImpactSomething"),nameof(ImpactBegin),nameof(ImpactEnd));
    Hook(harmony,AccessTools.Method(typeof(Projectile),"Impact",new[]{typeof(Thing),typeof(bool)}),nameof(BaseImpactBegin),null);
    Hook(harmony,AccessTools.Method(typeof(Thing),"SpawnSetup",new[]{typeof(Map),typeof(bool)}),null,nameof(SpawnEnd));
    Hook(harmony,AccessTools.Method(typeof(Thing),"Destroy",new[]{typeof(DestroyMode)}),nameof(DestroyBegin),null);
    installed=true;
    Log.Message("[DesyncDiagnostics] "+Probe.Version+" projectile spawn, launch, every flight tick, collision and impact probes installed.");
   } catch(Exception ex) {
    harmony.UnpatchAll(Owner); installed=false;
    Log.Warning("[DesyncDiagnostics] projectile probe disabled: "+ex);
   }
  }
  static void Hook(Harmony harmony,MethodInfo method,string prefix,string postfix) {
   if(method==null) throw new MissingMethodException("Projectile probe "+prefix+"/"+postfix);
   harmony.Patch(method,
    prefix:prefix==null?null:new HarmonyMethod(typeof(ProjectileProbe),prefix),
    postfix:postfix==null?null:new HarmonyMethod(typeof(ProjectileProbe),postfix));
  }
  static Row RowFor(Projectile p,string eventName,int map,int tick,ulong before,ulong after) {
   var origin=Origin(p); var dest=Destination(p); var pos=p.Position;
   return new Row {Event=eventName,Map=map,Tick=tick,Id=p.thingIDNumber,
    Def=p.def?.defName,Launcher=Launcher(p)?.thingIDNumber??0,
    Before=Ticks(p),After=Ticks(p),X=pos.x,Z=pos.z,
    OriginX=origin.x,OriginZ=origin.z,DestX=dest.x,DestZ=dest.z,
    RandBefore=before,RandAfter=after,Destroyed=p.Destroyed,Interface=MP.InInterface};
  }
  static string LauncherDetail(Thing thing,Vector3 launchOrigin) {
   if(thing==null) return "launcher=null originArg="+Vec(launchOrigin);
   var root=thing.Position.ToVector3Shifted();
   string detail="launcher="+thing.def?.defName+"#"+thing.thingIDNumber+
    " root="+Vec(root)+" originArg="+Vec(launchOrigin)+
    " delta="+Vec(launchOrigin-root);
   if(thing is Pawn pawn&&drawerField?.GetValue(pawn) is Pawn_DrawTracker drawer) {
    var jitter=jitterField?.GetValue(drawer) as JitterHandler;
    var lean=leanField?.GetValue(drawer) as PawnLeaner;
    detail+=" jitter="+(jitter==null?"?":Vec(jitter.CurrentOffset))+
     " lean="+(lean==null?"?":Vec(lean.LeanOffset));
   }
   return detail;
  }
  // Inputs to the flight time: a peer-dependent value here would make the same
  // shot land on different ticks. Read-only, never touches simulation state.
  static string FlightInputs(Projectile p,LocalTargetInfo used,LocalTargetInfo intended) {
   string start="?";
   try { start=Float(Convert.ToSingle(startingTicksProp!=null?startingTicksProp.GetValue(p):startingTicksField?.GetValue(p))); } catch { }
   string speed="?";
   try { speed=Float(p.def.projectile.SpeedTilesPerTick); } catch { }
   return " startTicks="+start+" speed="+speed+" ticksToImpact="+Ticks(p)+
    " usedTarget="+TargetPos(used)+" intendedTarget="+TargetPos(intended);
  }
  static string TargetPos(LocalTargetInfo target) {
   var thing=target.Thing;
   if(thing==null) return "cell="+target.Cell.x+","+target.Cell.z;
   return thing.def?.defName+"#"+thing.thingIDNumber+" cell="+thing.Position.x+","+thing.Position.z+
    " draw="+Vec(thing.DrawPos)+" interface="+MP.InInterface;
  }
  static string CellDetail(Map map,IntVec3 cell) {
   if(map==null||!cell.InBounds(map)) return "cell=out-of-bounds";
   var things=cell.GetThingList(map);
   var parts=things.Take(24).Select(t=>t.def?.defName+"#"+t.thingIDNumber+
    ":"+(t.Destroyed?"destroyed":"live")+":f="+(t.Faction?.loadID??0));
   return "cell="+cell.x+","+cell.z+" terrain="+cell.GetTerrain(map)?.defName+
    " filled="+cell.Filled(map)+" things="+things.Count+"["+string.Join(";",parts)+(things.Count>24?";...":"")+"]";
  }
  static void SpawnEnd(Thing __instance) {
   if(!Active||__instance is not Projectile p) return;
   try { Add(RowFor(p,"spawn",p.MapHeld?.uniqueID??0,Tick,RandState(),RandState())); }
   catch { errors++; }
  }
  static void LaunchBegin(Projectile __instance,ref State __state) {
   if(!Active) return;
   try { __state=new State {Valid=true,Map=__instance.MapHeld?.uniqueID??0,Tick=Tick,Rand=RandState(),Before=Ticks(__instance)}; }
   catch { errors++; }
  }
  static void LaunchEnd(Projectile __instance,Thing __0,Vector3 __1,LocalTargetInfo __2,LocalTargetInfo __3,State __state) {
   if(!__state.Valid) return;
   try {
    var row=RowFor(__instance,"launch",__state.Map,__state.Tick,__state.Rand,RandState());
    row.Before=__state.Before;
    row.Detail=LauncherDetail(__0,__1)+" used="+__2+" intended="+__3+FlightInputs(__instance,__2,__3);
    Add(row);
   } catch { errors++; }
  }
  static void TickBegin(Projectile __instance,int __0,ref State __state) {
   if(!Active) return;
   try {
    var pos=__instance.Position;
    __state=new State {Valid=true,Map=__instance.MapHeld?.uniqueID??0,Tick=Tick,
     Before=Ticks(__instance),X=pos.x,Z=pos.z,Rand=RandState(),Interface=MP.InInterface,Detail="delta="+__0};
   } catch { errors++; }
  }
  static void TickEnd(Projectile __instance,State __state) {
   if(!__state.Valid) return;
   try {
    var row=RowFor(__instance,"flight",__state.Map,__state.Tick,__state.Rand,RandState());
    row.Before=__state.Before; row.CellX=__state.X; row.CellZ=__state.Z; row.Interface=__state.Interface; row.Detail=__state.Detail;
    Add(row);
   } catch { errors++; }
  }
  static void CellBegin(Projectile __instance,IntVec3 __0,ref State __state) {
   if(!Active) return;
   try { __state=new State {Valid=true,Map=__instance.MapHeld?.uniqueID??0,Tick=Tick,
    Rand=RandState(),Before=Ticks(__instance),X=__0.x,Z=__0.z}; }
   catch { errors++; }
  }
  static void CellEnd(Projectile __instance,IntVec3 __0,bool __result,State __state) {
   if(!__state.Valid) return;
   try {
    var row=RowFor(__instance,"intercept.cell",__state.Map,__state.Tick,__state.Rand,RandState());
    row.Result=__result; row.CellX=__0.x; row.CellZ=__0.z;
    row.Detail=CellDetail(__instance.MapHeld,__0);
    Add(row);
   } catch { errors++; }
  }
  static void BetweenBegin(Projectile __instance,Vector3 __0,Vector3 __1,ref State __state) {
   if(!Active) return;
   try { __state=new State {Valid=true,Map=__instance.MapHeld?.uniqueID??0,Tick=Tick,
    Rand=RandState(),Before=Ticks(__instance),Detail="from="+Vec(__0)+" to="+Vec(__1)}; }
   catch { errors++; }
  }
  static void BetweenEnd(Projectile __instance,bool __result,State __state) {
   if(!__state.Valid) return;
   try {
    var row=RowFor(__instance,"intercept.between",__state.Map,__state.Tick,__state.Rand,RandState());
    row.Result=__result; row.Before=__state.Before; row.Detail=__state.Detail;
    Add(row);
   } catch { errors++; }
  }
  static void ImpactBegin(Projectile __instance,ref State __state) {
   if(!Active) return;
   try {
    var row=RowFor(__instance,"impact.begin",__instance.MapHeld?.uniqueID??0,Tick,RandState(),RandState());
    row.Detail="here="+CellDetail(__instance.MapHeld,__instance.Position)+
     " target="+CellDetail(__instance.MapHeld,__instance.intendedTarget.Cell);
    Add(row);
    __state=new State {Valid=true,Map=row.Map,Tick=row.Tick,Rand=row.RandBefore,Before=row.Before};
   } catch { errors++; }
  }
  static void ImpactEnd(Projectile __instance,State __state) {
   if(!__state.Valid) return;
   try {
    var row=RowFor(__instance,"impact.end",__state.Map,__state.Tick,__state.Rand,RandState());
    row.Before=__state.Before; Add(row);
   } catch { errors++; }
  }
  static void BaseImpactBegin(Projectile __instance,Thing __0,bool __1) {
   if(!Active) return;
   try {
    var row=RowFor(__instance,"impact.base",__instance.MapHeld?.uniqueID??0,Tick,RandState(),RandState());
    row.Detail="hit="+(__0==null?"null":__0.def?.defName+"#"+__0.thingIDNumber+
     "@"+__0.Position.x+","+__0.Position.z)+" shield="+__1;
    Add(row);
   } catch { errors++; }
  }
  static void DestroyBegin(Thing __instance) {
   if(!Active||__instance is not Projectile p) return;
   try { Add(RowFor(p,"destroy",p.MapHeld?.uniqueID??0,Tick,RandState(),RandState())); }
   catch { errors++; }
  }
  internal static void Reset() {
   if(!installed) return;
   try {
    Add(new Row {Event="game.finalize",Tick=Tick,RandBefore=RandState(),RandAfter=RandState()});
    foreach(var map in Find.Maps) foreach(var thing in map.listerThings.AllThings)
     if(thing is Projectile p) Add(RowFor(p,"load.projectile",map.uniqueID,Tick,RandState(),RandState()));
   } catch { errors++; }
  }
  internal static void MarkJoinPoint() {
   if(!installed) return;
   try { Add(new Row {Event="joinpoint.begin",Tick=Tick,RandBefore=RandState(),RandAfter=RandState()}); }
   catch { errors++; }
  }
  internal static void DumpState(string dir,string stamp,string phase) {
   if(!installed) return;
   try {
    using(var writer=new StreamWriter(Path.Combine(dir,"ProjectileState-"+stamp+".tsv"))) {
     writer.WriteLine("# DesyncDiagnostics "+Probe.Version+" active projectiles at "+phase);
     Header(writer);
     foreach(var map in Find.Maps) foreach(var thing in map.listerThings.AllThings)
      if(thing is Projectile p) Write(writer,0,RowFor(p,"snapshot",map.uniqueID,Tick,RandState(),RandState()));
    }
   } catch(Exception ex) { Log.Warning("[DesyncDiagnostics] projectile state dump failed: "+ex); }
  }
  internal static void Dump(string dir,string stamp) {
   if(!installed) return;
   DumpEvents(dir,stamp);
   DumpState(dir,stamp,"desync");
  }
  // Also written by the host at its join point, so both peers' journals cover the same ticks.
  internal static void DumpEvents(string dir,string stamp) {
   if(!installed||dumping) return;
   dumping=true;
   try {
    using(var writer=new StreamWriter(Path.Combine(dir,"ProjectileEvents-"+stamp+".tsv"))) {
     writer.WriteLine("# DesyncDiagnostics "+Probe.Version+" captured="+total+" retained="+count+" evicted="+(total-count)+" errors="+errors);
     Header(writer);
     int first=(next-count+Capacity)%Capacity;
     for(int i=0;i<count;i++) Write(writer,total-count+i,rows[(first+i)%Capacity]);
    }
   } catch(Exception ex) { Log.Warning("[DesyncDiagnostics] projectile dump failed: "+ex); }
   finally { dumping=false; }
  }
  static void Header(StreamWriter writer) => writer.WriteLine("seq\tmap\ttick\tevent\tid\tdef\tlauncher\tbefore\tafter\tx\tz\tcellX\tcellZ\toriginX\toriginZ\tdestX\tdestZ\trandBefore\trandAfter\tinterface\tresult\tdestroyed\tdetail");
  static void Write(StreamWriter writer,long seq,Row row) {
   writer.WriteLine(string.Join("\t",new object[]{seq,row.Map,row.Tick,Clean(row.Event),row.Id,Clean(row.Def),row.Launcher,
    row.Before,row.After,row.X,row.Z,row.CellX,row.CellZ,
    Float(row.OriginX),Float(row.OriginZ),Float(row.DestX),Float(row.DestZ),
    row.RandBefore,row.RandAfter,row.Interface,row.Result,row.Destroyed,Clean(row.Detail)}));
  }
 }
}
