using System;
using System.IO;
using System.Reflection;
using HarmonyLib;
using Multiplayer.API;
using RimWorld;
using Verse;

namespace DesyncDiagnostics {
 public sealed class DiagnosticsMod : Mod {
  public DiagnosticsMod(ModContentPack content) : base(content) {
   LongEventHandler.ExecuteWhenFinished(Probe.Install);
  }
 }
 public sealed class DiagnosticsGameComponent : GameComponent {
  public DiagnosticsGameComponent(Game game) { }
  public override void FinalizeInit() { Probe.Reset(); }
 }
 internal static class Probe {
  const string Owner="simone.desyncdiagnostics";
  internal const string Version="0.18.18";
  const int Capacity=262144;
  struct Row {
   internal int Map,Tick,Pawn,X,Z;
   internal ulong RandBefore,RandAfter;
   internal string Name,Event,Job,Detail;
  }
  struct ThingTickState { internal bool Valid; internal ulong Rand; internal int Map,Tick; }
  struct ManagerState { internal bool Valid; internal ulong Rand; internal int Map,Tick; internal string Name; }
  static readonly Row[] rows=new Row[Capacity];
  static int next,count; static long total,errors;
  static bool enabled,dumping;
  static readonly FieldInfo GasDensity=AccessTools.Field(typeof(GasGrid),"gasDensity");
  static readonly FieldInfo MapGas=AccessTools.Field(typeof(Map),"gasGrid");
  static readonly MethodInfo RandStateGetter=AccessTools.PropertyGetter(typeof(Rand),"StateCompressed");
  [ThreadStatic] static int currentPostTickMap;
  static bool Active => enabled && !dumping && MP.IsInMultiplayer && !MP.InInterface;

  internal static void Install() {
   var baseHarmony=new Harmony(Owner);
   try {
    var window=AccessTools.TypeByName("Multiplayer.Client.DesyncedWindow");
    if(window==null) throw new MissingMemberException("DesyncedWindow");
    foreach(var ctor in window.GetConstructors(BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance))
     baseHarmony.Patch(ctor,prefix:new HarmonyMethod(typeof(Probe),nameof(Dump)));
    Hook(baseHarmony,AccessTools.Method(AccessTools.TypeByName("Multiplayer.Client.AsyncTime.AsyncWorldTimeComp"),"CreateJoinPointAndSendIfHost"),nameof(JoinPointCheckpoint));
    enabled=true;
   } catch(Exception ex) {
    enabled=false; baseHarmony.UnpatchAll(Owner);
    Log.Warning("[DesyncDiagnostics] disabled: "+ex); return;
   }
   var thingHarmony=new Harmony(Owner+".thingrng");
   try {
    HookPair(thingHarmony,AccessTools.Method(typeof(Thing),"DoTick"),nameof(ThingTickBegin),nameof(ThingTickEnd));
    HookPair(thingHarmony,AccessTools.Method(typeof(Map),"MapPostTick"),nameof(MapPostTickBegin),nameof(MapPostTickEnd));
    Log.Message("[DesyncDiagnostics] "+Version+" continuous all-map Thing.DoTick RNG attribution installed.");
   } catch(Exception ex) {
    thingHarmony.UnpatchAll(thingHarmony.Id);
    Log.Warning("[DesyncDiagnostics] Thing.DoTick attribution disabled: "+ex);
   }
   var managerHarmony=new Harmony(Owner+".managers");
   try {
    HookPair(managerHarmony,AccessTools.Method(typeof(GasGrid),"Tick"),nameof(ManagerTickBegin),nameof(ManagerTickEnd));
    HookPair(managerHarmony,AccessTools.Method(typeof(PowerNetManager),"PowerNetsTick"),nameof(ManagerTickBegin),nameof(ManagerTickEnd));
    Log.Message("[DesyncDiagnostics] "+Version+" gas and power manager RNG stages installed.");
   } catch(Exception ex) {
    managerHarmony.UnpatchAll(managerHarmony.Id);
    Log.Warning("[DesyncDiagnostics] manager RNG stages disabled: "+ex);
   }
   InstallTargeted("combat", CombatProbe.Install);
   InstallTargeted("construction", ConstructionProbe.Install);
   InstallTargeted("reading", ReadingProbe.Install);
   InstallTargeted("cleaning", CleaningProbe.Install);
   InstallTargeted("workselection", WorkSelectionProbe.Install);
   InstallTargeted("pathprogress", PathProgressProbe.Install);
   InstallTargeted("movementinputs", MovementInputsProbe.Install);
   InstallTargeted("animalwander", AnimalWanderProbe.Install);
   InstallTargeted("jobtransition", JobTransitionProbe.Install);
   InstallTargeted("haulselection", HaulSelectionProbe.Install);
   InstallTargeted("joyselection", JoySelectionProbe.Install);
  }
  static void InstallTargeted(string name,Action install) {
   try { install(); } catch(Exception ex) {
    new Harmony(Owner+"."+name).UnpatchAll(Owner+"."+name);
    Log.Warning("[DesyncDiagnostics] "+name+" probe disabled: "+ex);
   }
  }
  static void WriteTargeted(string dir,string stamp) {
   try { CombatProbe.Write(dir,stamp); } catch(Exception ex) { Log.Warning("[DesyncDiagnostics] combat dump failed: "+ex); }
   try { ConstructionProbe.Write(dir,stamp); } catch(Exception ex) { Log.Warning("[DesyncDiagnostics] construction dump failed: "+ex); }
   try { CleaningProbe.Write(dir,stamp); } catch(Exception ex) { Log.Warning("[DesyncDiagnostics] cleaning dump failed: "+ex); }
   try { ReadingProbe.Write(dir,stamp); } catch(Exception ex) { Log.Warning("[DesyncDiagnostics] reading dump failed: "+ex); }
   try { WorkSelectionProbe.Write(dir,stamp); } catch(Exception ex) { Log.Warning("[DesyncDiagnostics] work selection dump failed: "+ex); }
   try { PathProgressProbe.Write(dir,stamp); } catch(Exception ex) { Log.Warning("[DesyncDiagnostics] path dump failed: "+ex); }
   try { JoySelectionProbe.Write(dir,stamp); } catch(Exception ex) { Log.Warning("[DesyncDiagnostics] joy selection dump failed: "+ex); }
   try { HaulSelectionProbe.Write(dir,stamp); } catch(Exception ex) { Log.Warning("[DesyncDiagnostics] haul selection dump failed: "+ex); }
   try { JobTransitionProbe.Write(dir,stamp); } catch(Exception ex) { Log.Warning("[DesyncDiagnostics] job transition dump failed: "+ex); }
   try { AnimalWanderProbe.Write(dir,stamp); } catch(Exception ex) { Log.Warning("[DesyncDiagnostics] animal wander dump failed: "+ex); }
   try { MovementInputsProbe.Write(dir,stamp); } catch(Exception ex) { Log.Warning("[DesyncDiagnostics] movement inputs dump failed: "+ex); }
  }
  static void Hook(Harmony harmony,MethodInfo method,string prefix) {
   if(method==null) throw new MissingMethodException(prefix);
   harmony.Patch(method,prefix:new HarmonyMethod(typeof(Probe),prefix));
  }
  static void HookPair(Harmony harmony,MethodInfo method,string prefix,string postfix) {
   if(method==null) throw new MissingMethodException(prefix);
   harmony.Patch(method,prefix:new HarmonyMethod(typeof(Probe),prefix),postfix:new HarmonyMethod(typeof(Probe),postfix));
  }
  static void Add(Row row) {
   rows[next]=row; next=(next+1)%Capacity; if(count<Capacity) count++; total++;
  }
  static ulong RandState() => (ulong)RandStateGetter.Invoke(null,null);
  static void Phase(Map map,string stage) {
   if(!Active||map==null) return;
   try { Add(new Row { Event="rng.phase",Map=map.uniqueID,Tick=Find.TickManager.TicksGame,
    Detail=stage,RandBefore=RandState() }); }
   catch { errors++; }
  }
  static void MapPostTickBegin(Map __instance) {
   currentPostTickMap=__instance?.uniqueID??0;
   Phase(__instance,"map.post.begin");
  }
  static void MapPostTickEnd(Map __instance) { Phase(__instance,"map.post.end"); currentPostTickMap=0; }
  static void ManagerTickBegin(MethodBase __originalMethod,ref ManagerState __state) {
   if(!Active||currentPostTickMap==0) return;
   try { __state=new ManagerState {Valid=true,Map=currentPostTickMap,
    Tick=Find.TickManager.TicksGame,Rand=RandState(),
    Name=__originalMethod.DeclaringType?.Name+"."+__originalMethod.Name}; }
   catch { errors++; }
  }
  static void ManagerTickEnd(ManagerState __state) {
   if(!__state.Valid) return;
   try { Add(new Row {Event="rng.manager",Map=__state.Map,Tick=__state.Tick,
    Detail=__state.Name,RandBefore=__state.Rand,RandAfter=RandState()}); }
   catch { errors++; }
  }
  static void ThingTickBegin(Thing __instance,out ThingTickState __state) {
   __state=default;
   if(!Active||__instance==null) return;
   try {
    var map=__instance.MapHeld; if(map==null) return;
    int tick=Find.TickManager?.TicksGame??0; if(tick<=0) return;
    __state=new ThingTickState { Valid=true,Rand=RandState(),Map=map.uniqueID,Tick=tick };
   } catch { errors++; }
  }
  static void ThingTickEnd(Thing __instance,ThingTickState __state) {
   if(!__state.Valid) return;
   try {
    ulong after=RandState(); if(after==__state.Rand) return;
    var pawn=__instance as Pawn; var pos=__instance.Position;
    Add(new Row { Event="thing.rng",Map=__state.Map,Tick=__state.Tick,
     Pawn=__instance.thingIDNumber,Name=pawn?.Name?.ToStringShort??__instance.def?.label??__instance.def?.defName,
     Job=pawn?.CurJob?.def?.defName,X=pos.x,Z=pos.z,
     RandBefore=__state.Rand,RandAfter=after,
     Detail=__instance.GetType().FullName+" def="+__instance.def?.defName+
      " spawned="+__instance.Spawned+" mapHeld="+(__instance.MapHeld?.uniqueID??0) });
   } catch { errors++; }
  }
  internal static void Reset() {
   if(enabled) { Add(new Row {Event="game.finalize",Tick=Find.TickManager?.TicksGame??0}); try { ConstructionProbe.Checkpoint("game.finalize"); } catch { errors++; } try { CleaningProbe.Checkpoint("game.finalize"); } catch { errors++; } try { PathProgressProbe.MarkReloadCheckpoint(); PathProgressProbe.Checkpoint("game.finalize"); } catch { errors++; } }
  }
  internal static void JoinPointCheckpoint() {
   if(!enabled||dumping) return; dumping=true;
   try {
    Add(new Row {Event="joinpoint.begin",Tick=Find.TickManager?.TicksGame??0});
    try { ConstructionProbe.Checkpoint("joinpoint.begin"); } catch { errors++; }
    try { CleaningProbe.Checkpoint("joinpoint.begin"); } catch { errors++; }
    try { PathProgressProbe.Checkpoint("joinpoint.begin"); } catch { errors++; }
    var dir=Path.Combine(GenFilePaths.SaveDataFolderPath,"DesyncDiagnostics");
    Directory.CreateDirectory(dir);
    var stamp=DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff");
    // The host never opens a DesyncedWindow, so without these its journal is lost
    // and a desync can only be read from the joiner's side.
    SaveEvents(Path.Combine(dir,"Events-"+stamp+".tsv"));
    WriteTargeted(dir,stamp);
    try { SaveGasState(Path.Combine(dir,"GasState-"+stamp+".tsv")); }
    catch(Exception ex) { Log.Warning("[DesyncDiagnostics] join-point gas checkpoint failed: "+ex); }
    Log.Message("[DesyncDiagnostics] "+Version+" host join-point checkpoint "+stamp+" at "+dir);
   } catch(Exception ex) { Log.Warning("[DesyncDiagnostics] join-point checkpoint failed: "+ex); }
   finally { dumping=false; }
  }
  internal static void Dump() {
   if(!enabled||dumping) return; dumping=true;
   try {
    var dir=Path.Combine(GenFilePaths.SaveDataFolderPath,"DesyncDiagnostics");
    Directory.CreateDirectory(dir);
    var stamp=DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff");
    SaveEvents(Path.Combine(dir,"Events-"+stamp+".tsv"));
    WriteTargeted(dir,stamp);
    try { SaveGasState(Path.Combine(dir,"GasState-"+stamp+".tsv")); }
    catch(Exception ex) { Log.Warning("[DesyncDiagnostics] gas snapshot failed: "+ex); }
    Log.Message("[DesyncDiagnostics] "+Version+" full desync dump "+stamp+" at "+dir);
   } catch(Exception ex) { Log.Warning("[DesyncDiagnostics] dump failed: "+ex); }
   finally { dumping=false; }
  }
  static string Clean(string value)=>(value??"-").Replace('\t',' ').Replace('\r',' ').Replace('\n',' ');
  static void SaveEvents(string path) {
   using(var writer=new StreamWriter(path)) {
    writer.WriteLine("# DesyncDiagnostics "+Version+" captured="+total+" retained="+count+" evicted="+(total-count)+" errors="+errors);
    writer.WriteLine("seq\tmap\ttick\tevent\tpawn\tname\tjob\tx\tz\trandBefore\trandAfter\tdetail");
    int first=(next-count+Capacity)%Capacity;
    for(int i=0;i<count;i++) {
     var row=rows[(first+i)%Capacity];
     writer.WriteLine(string.Join("\t",new object[]{total-count+i,row.Map,row.Tick,row.Event,row.Pawn,Clean(row.Name),Clean(row.Job),row.X,row.Z,row.RandBefore,row.RandAfter,Clean(row.Detail)}));
    }
   }
  }
  static void SaveGasState(string path) {
   using(var writer=new StreamWriter(path)) {
    writer.WriteLine("# DesyncDiagnostics "+Version+" nonzero gas cells at dump; absent cells are zero");
    writer.WriteLine("map\twidth\tindex\tpacked");
    foreach(var map in Find.Maps) {
     var grid=MapGas.GetValue(map) as GasGrid;
     var density=grid==null?null:GasDensity.GetValue(grid) as uint[];
     if(density==null) continue;
     writer.WriteLine("# map="+map.uniqueID+" width="+map.Size.x+" cells="+density.Length);
     for(int i=0;i<density.Length;i++) if(density[i]!=0)
      writer.WriteLine(map.uniqueID+"\t"+map.Size.x+"\t"+i+"\t"+density[i]);
    }
   }
  }
 }
}
