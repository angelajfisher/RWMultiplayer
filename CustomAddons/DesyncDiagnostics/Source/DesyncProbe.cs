using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Multiplayer.API;
using RimWorld;
using Verse;
using Verse.AI;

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
  internal const string Version="0.16.13";
  const int Capacity=262144;
  struct Row {
   internal int Map,Tick,Pawn,JobId,TargetId,X,Z,Amount,GasType,BeforeOrder,AfterOrder,Cycle;
   internal uint RawBefore,RawAfter,North,East,South,West;
   internal ulong RandBefore,RandAfter;
   internal string Name,Event,Job,Duty,Condition,Detail,CallStack;
  }
  struct AnimalState { internal bool Valid; internal ulong Rand; internal int X,Z; }
  struct EnvironmentState { internal bool Valid; internal ulong Rand; internal IntVec3 Cell; internal string Before; }
  struct SnowState { internal bool Valid; internal Map Map; internal IntVec3 Cell; internal float Before,Argument; internal ulong Rand; }
  struct ThingTickState { internal bool Valid; internal ulong Rand; internal int Map,Tick; }
  struct ManagerState { internal bool Valid; internal ulong Rand; internal int Map,Tick; internal string Name; }
  sealed class SnowSnapshot {
   internal string Phase,Time; internal int Map,Tick,Width,Height; internal float[] Depth;
  }
  sealed class SnowBytes {
   internal string Phase,Time; internal int Map,Tick,Length; internal ulong Hash;
  }
  static readonly Row[] rows=new Row[Capacity];
  static readonly List<SnowSnapshot> snowSnapshots=new List<SnowSnapshot>();
  static readonly List<SnowBytes> snowBytes=new List<SnowBytes>();
  static readonly List<Row> loadSnowRows=new List<Row>();
  static int next,count; static long total,errors;
  static bool enabled,dumping;
  static readonly FieldInfo GasMap=AccessTools.Field(typeof(GasGrid),"map");
  static readonly FieldInfo GasCycle=AccessTools.Field(typeof(GasGrid),"cycleIndexDiffusion");
  static readonly FieldInfo GasDensity=AccessTools.Field(typeof(GasGrid),"gasDensity");
  static readonly FieldInfo MapGas=AccessTools.Field(typeof(Map),"gasGrid");
  static readonly MethodInfo ShuffleWrapper=AccessTools.Method(typeof(Probe),nameof(ShuffleGas));
  static readonly MethodInfo RandStateGetter=AccessTools.PropertyGetter(typeof(Rand),"StateCompressed");
  static readonly FieldInfo DriverToilIndex=AccessTools.Field(typeof(JobDriver),"curToilIndex");
  static readonly FieldInfo SteadyMap=AccessTools.Field(typeof(SteadyEnvironmentEffects),"map");
  static readonly FieldInfo SteadySnowRate=AccessTools.Field(typeof(SteadyEnvironmentEffects),"snowRate");
  static readonly FieldInfo SteadyRainRate=AccessTools.Field(typeof(SteadyEnvironmentEffects),"rainRate");
  static readonly FieldInfo SteadySandRate=AccessTools.Field(typeof(SteadyEnvironmentEffects),"sandRate");
  static readonly FieldInfo SnowMap=AccessTools.Field(typeof(SnowGrid),"map");
  static readonly MethodInfo RandChance=AccessTools.Method(typeof(Rand),"Chance",new[] {typeof(float)});
  static readonly MethodInfo RandValue=AccessTools.PropertyGetter(typeof(Rand),"Value");
  static readonly MethodInfo ChanceWrapper=AccessTools.Method(typeof(Probe),nameof(ChanceInEnvironment));
  static readonly MethodInfo ValueWrapper=AccessTools.Method(typeof(Probe),nameof(ValueInEnvironment));
  [ThreadStatic] static int currentPostTickMap;
  [ThreadStatic] static IntVec3 currentEnvironmentCell;
  [ThreadStatic] static Map currentEnvironmentMap;
  [ThreadStatic] static bool inEnvironmentCell;
  [ThreadStatic] static HashSet<int> loadingSnowMaps;
  [ThreadStatic] static Map currentSnowExposeMap;
  static bool Active => enabled && !dumping && MP.IsInMultiplayer && !MP.InInterface;
  static bool Track(Pawn pawn) => Active && pawn!=null && pawn.Spawned && pawn.RaceProps?.Humanlike==true;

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
   RealDiningProbe.Install();
   ProjectileProbe.Install();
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
  }
  static void Hook(Harmony harmony,MethodInfo method,string prefix) {
   if(method==null) throw new MissingMethodException(prefix);
   harmony.Patch(method,prefix:new HarmonyMethod(typeof(Probe),prefix));
  }
  static void HookPair(Harmony harmony,MethodInfo method,string prefix,string postfix) {
   if(method==null) throw new MissingMethodException(prefix);
   harmony.Patch(method,prefix:new HarmonyMethod(typeof(Probe),prefix),postfix:new HarmonyMethod(typeof(Probe),postfix));
  }
  internal static IEnumerable<CodeInstruction> EnvironmentTranspiler(IEnumerable<CodeInstruction> source) {
   var codes=source.ToList(); int chanceSite=0,valueCount=0;
   for(int i=0;i<codes.Count;i++) {
    var code=codes[i];
    if(code.opcode!=OpCodes.Call&&code.opcode!=OpCodes.Callvirt) continue;
    if(code.operand is MethodInfo method&&method==RandChance) {
     var site=new CodeInstruction(OpCodes.Ldc_I4,++chanceSite);
     site.labels.AddRange(code.labels); code.labels.Clear();
     site.blocks.AddRange(code.blocks); code.blocks.Clear();
     codes.Insert(i,site);
     codes[i+1]=new CodeInstruction(OpCodes.Call,ChanceWrapper);
     i++;
    } else if(code.operand is MethodInfo valueMethod&&valueMethod==RandValue) {
     code.operand=ValueWrapper; valueCount++;
    }
   }
   if(chanceSite==0&&valueCount==0) throw new InvalidOperationException("No direct environment RNG call sites found");
   Log.Message("[DesyncDiagnostics] environment RNG sites: chance="+chanceSite+" value="+valueCount);
   return codes;
  }
  static bool ChanceInEnvironment(float chance,int site) {
   bool record=inEnvironmentCell&&Active;
   ulong before=0;
   if(record) try { before=RandState(); } catch { errors++; record=false; }
   bool result=Rand.Chance(chance);
   if(record) try { Add(new Row { Event="environment.chance",Map=currentEnvironmentMap?.uniqueID??0,
    Tick=Find.TickManager.TicksGame,X=currentEnvironmentCell.x,Z=currentEnvironmentCell.z,
    RandBefore=before,RandAfter=RandState(),Detail="site="+site+" chance="+chance+" result="+result }); }
   catch { errors++; }
   return result;
  }
  static float ValueInEnvironment() {
   bool record=inEnvironmentCell&&Active;
   ulong before=0;
   if(record) try { before=RandState(); } catch { errors++; record=false; }
   float value=Rand.Value;
   if(record) try { Add(new Row { Event="environment.value",Map=currentEnvironmentMap?.uniqueID??0,
    Tick=Find.TickManager.TicksGame,X=currentEnvironmentCell.x,Z=currentEnvironmentCell.z,
    RandBefore=before,RandAfter=RandState(),Detail="value="+value }); }
   catch { errors++; }
   return value;
  }
  internal static IEnumerable<CodeInstruction> GasTranspiler(IEnumerable<CodeInstruction> source) {
   var codes=source.ToList(); int found=0;
   for(int i=0;i<codes.Count;i++) {
    var code=codes[i];
    if((code.opcode!=OpCodes.Call&&code.opcode!=OpCodes.Callvirt)||
       !(code.operand is MethodInfo method)||method.Name!="Shuffle"||
       method.DeclaringType!=typeof(GenList)||!method.IsGenericMethod||
       method.GetGenericArguments()[0]!=typeof(IntVec3)) continue;
    var loadGrid=new CodeInstruction(OpCodes.Ldarg_0);
    loadGrid.labels.AddRange(code.labels); code.labels.Clear();
    loadGrid.blocks.AddRange(code.blocks); code.blocks.Clear();
    codes.Insert(i,loadGrid);
    codes.Insert(i+1,new CodeInstruction(OpCodes.Ldarg_1));
    codes[i+2]=new CodeInstruction(OpCodes.Call,ShuffleWrapper);
    found++; i+=2;
   }
   if(found!=1) throw new InvalidOperationException("Expected one GasGrid direction shuffle, found "+found);
   return codes;
  }
  static int Direction(IntVec3 cell) => cell.x>0?1:cell.x<0?2:cell.z>0?3:cell.z<0?4:0;
  static int Order(IList<IntVec3> directions) {
   int value=directions.Count;
   for(int i=0;i<directions.Count&&i<4;i++) value|=Direction(directions[i])<<(3*i+4);
   return value;
  }
  static uint At(GasGrid grid,Map map,IntVec3 cell) => cell.InBounds(map)?grid.GetDirect(cell):0;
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
  static void ManagerBegin(MethodBase __originalMethod) {
   if(!Active||currentPostTickMap==0) return;
   try { Add(new Row { Event="rng.stage",Map=currentPostTickMap,Tick=Find.TickManager.TicksGame,
    Detail=__originalMethod.DeclaringType?.Name+"."+__originalMethod.Name,RandBefore=RandState() }); }
   catch { errors++; }
  }
  static void GasTickBegin(GasGrid __instance) {
   if(!Active) return;
   try { Phase((Map)GasMap.GetValue(__instance),"gas.tick.begin"); }
   catch { errors++; }
  }
  // Replaces only the already-invoked shuffle. Reads never advance Rand.
  internal static void ShuffleGas(IList<IntVec3> directions,GasGrid grid,IntVec3 cell) {
   bool record=Active; Row row=default;
   if(record) try {
    var map=(Map)GasMap.GetValue(grid);
    if(map==null) record=false;
    else row=new Row {
     Event="gas.diffuse",Map=map.uniqueID,Tick=Find.TickManager.TicksGame,
     X=cell.x,Z=cell.z,Cycle=(int)GasCycle.GetValue(grid),BeforeOrder=Order(directions),
     RawBefore=grid.GetDirect(cell),
     North=At(grid,map,cell+IntVec3.North),East=At(grid,map,cell+IntVec3.East),
     South=At(grid,map,cell+IntVec3.South),West=At(grid,map,cell+IntVec3.West)
    };
   } catch { errors++; record=false; }
   if(record) try { row.RandBefore=RandState(); } catch { errors++; }
   try { GenList.Shuffle(directions); }
   finally {
    if(record) try { row.RandAfter=RandState(); row.AfterOrder=Order(directions); row.RawAfter=grid.GetDirect(cell); Add(row); }
    catch { errors++; }
   }
  }
  static void GasAddBefore(GasGrid __instance,IntVec3 __0,out uint __state) {
   __state=0; if(!Active) return;
   try { __state=__instance.GetDirect(__0); } catch { errors++; }
  }
  static void GasAddAfter(GasGrid __instance,IntVec3 __0,GasType __1,int __2,uint __state) {
   if(!Active) return;
   try {
    var map=(Map)GasMap.GetValue(__instance); if(map==null) return;
    Add(new Row { Event="gas.add",Map=map.uniqueID,Tick=Find.TickManager.TicksGame,
     X=__0.x,Z=__0.z,GasType=(int)__1,Amount=__2,RawBefore=__state,
     RawAfter=__instance.GetDirect(__0) });
   } catch { errors++; }
  }
  static AnimalState BeginAnimal(Pawn pawn) {
   if(!Active||pawn==null||!pawn.Spawned||pawn.RaceProps?.Animal!=true) return default;
   try { return new AnimalState { Valid=true,Rand=RandState(),X=pawn.Position.x,Z=pawn.Position.z }; }
   catch { errors++; return default; }
  }
  static void EndAnimal(Pawn pawn,AnimalState state,string eventName,bool onlyMoved) {
   if(!state.Valid||pawn?.Map==null) return;
   try {
    var pos=pawn.Position;
    if(onlyMoved&&pos.x==state.X&&pos.z==state.Z) return;
    Add(new Row { Event=eventName,Map=pawn.Map.uniqueID,Tick=Find.TickManager.TicksGame,
     Pawn=pawn.thingIDNumber,Name=pawn.Name?.ToStringShort??pawn.def?.label??pawn.def?.defName,
     Job=pawn.CurJob?.def?.defName,X=pos.x,Z=pos.z,
     Detail="from="+state.X+","+state.Z,RandBefore=state.Rand,RandAfter=RandState() });
   } catch { errors++; }
  }
  static void AnimalPathBegin(Pawn ___pawn,out AnimalState __state) { __state=BeginAnimal(___pawn); }
  static void AnimalPathEnd(Pawn ___pawn,AnimalState __state) { EndAnimal(___pawn,__state,"animal.path",true); }
  static void AnimalFilthBegin(Pawn ___pawn,out AnimalState __state) { __state=BeginAnimal(___pawn); }
  static void AnimalFilthEnd(Pawn ___pawn,AnimalState __state) { EndAnimal(___pawn,__state,"animal.filth",false); }
  static void AnimalAgeBegin(Pawn __0,out AnimalState __state) { __state=BeginAnimal(__0); }
  static void AnimalAgeEnd(Pawn __0,AnimalState __state) { EndAnimal(__0,__state,"animal.age",false); }
  static EnvironmentState BeginEnvironment(IntVec3 cell,SteadyEnvironmentEffects steady=null) {
   if(!Active) return default;
   try {
    var state=new EnvironmentState { Valid=true,Rand=RandState(),Cell=cell };
    if(steady!=null) {
     var map=(Map)SteadyMap.GetValue(steady);
     state.Before=EnvironmentCellDetail(map,cell)+
      " snowRate="+SteadySnowRate?.GetValue(steady)+
      " rainRate="+SteadyRainRate?.GetValue(steady)+
      " sandRate="+SteadySandRate?.GetValue(steady);
    }
    return state;
   }
   catch { errors++; return default; }
  }
  static string EnvironmentCellDetail(Map map,IntVec3 cell) {
   if(map==null||!cell.InBounds(map)) return "outside";
   var things=map.thingGrid.ThingsListAt(cell);
   var parts=new List<string>();
   for(int i=0;i<things.Count&&i<8;i++)
    parts.Add(things[i].def?.defName+"#"+things[i].thingIDNumber+
     (things[i] is Filth?":rainWashes="+things[i].def?.filth?.rainWashes: ""));
   return "terrain="+map.terrainGrid.TerrainAt(cell)?.defName+
    " roof="+map.roofGrid.Roofed(cell)+
    " snow="+map.snowGrid.GetDepth(cell)+" sand="+map.sandGrid.GetDepth(cell)+
    " things="+things.Count+
    "["+string.Join(";",parts)+(things.Count>8?";...":"")+"]";
  }
  static void EndEnvironment(SteadyEnvironmentEffects steady,EnvironmentState state,string eventName) {
   if(!state.Valid) return;
   try {
    ulong after=RandState();
    if(after==state.Rand&&eventName!="environment.cell") return;
    var map=(Map)SteadyMap.GetValue(steady);
    if(map==null) return;
    Add(new Row { Event=eventName,Map=map.uniqueID,Tick=Find.TickManager.TicksGame,
     X=state.Cell.x,Z=state.Cell.z,RandBefore=state.Rand,RandAfter=after,
     Detail=eventName=="environment.cell"?"before="+state.Before+" after="+EnvironmentCellDetail(map,state.Cell):"rain-fire" });
   } catch { errors++; }
  }
  static void RainFireBegin(out EnvironmentState __state) { __state=BeginEnvironment(IntVec3.Invalid); }
  static void RainFireEnd(SteadyEnvironmentEffects __instance,EnvironmentState __state) { EndEnvironment(__instance,__state,"environment.rainfire"); }
  static void SteadyCellBegin(SteadyEnvironmentEffects __instance,IntVec3 __0,out EnvironmentState __state) {
   __state=BeginEnvironment(__0,__instance);
   if(__state.Valid) try {
    currentEnvironmentCell=__0;
    currentEnvironmentMap=(Map)SteadyMap.GetValue(__instance);
    inEnvironmentCell=true;
   } catch { errors++; __state=default; inEnvironmentCell=false; currentEnvironmentMap=null; }
  }
  static void SteadyCellEnd(SteadyEnvironmentEffects __instance,EnvironmentState __state) {
   EndEnvironment(__instance,__state,"environment.cell"); inEnvironmentCell=false; currentEnvironmentMap=null;
  }
  static void EnvironmentHelperBegin(out ulong __state) {
   __state=0;
   if(inEnvironmentCell) try { __state=RandState(); } catch { errors++; }
  }
  static void EnvironmentHelperEnd(MethodBase __originalMethod,ulong __state) {
   if(!inEnvironmentCell) return;
   try {
    ulong after=RandState(); if(after==__state) return;
    var map=currentEnvironmentMap; if(map==null) return;
    Add(new Row { Event="environment.helper",Map=map.uniqueID,Tick=Find.TickManager.TicksGame,
     X=currentEnvironmentCell.x,Z=currentEnvironmentCell.z,RandBefore=__state,RandAfter=after,
     Detail=__originalMethod.Name });
   } catch { errors++; }
  }
  static void CaptureSnow(Map map,string phase) {
   if(map?.snowGrid==null) return;
   try {
    int area=map.Area;
    var depth=new float[area];
    for(int i=0;i<area;i++) depth[i]=map.snowGrid.GetDepth(map.cellIndices.IndexToCell(i));
    snowSnapshots.Add(new SnowSnapshot { Phase=phase,Time=DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff"),
     Map=map.uniqueID,Tick=Find.TickManager?.TicksGame??0,Width=map.Size.x,Height=map.Size.z,Depth=depth });
    if(snowSnapshots.Count>24) snowSnapshots.RemoveAt(0);
   } catch { errors++; }
  }
  static void SnowExposeBegin(SnowGrid __instance) {
   try {
    currentSnowExposeMap=(Map)SnowMap.GetValue(__instance);
    if(Scribe.mode==LoadSaveMode.Saving) CaptureSnow(currentSnowExposeMap,"save.before");
   } catch { errors++; }
  }
  static void SnowExposeEnd(SnowGrid __instance) {
   try {
    if(Scribe.mode==LoadSaveMode.LoadingVars) {
     var map=(Map)SnowMap.GetValue(__instance);
     CaptureSnow(map,"load.after-expose");
     if(map!=null) (loadingSnowMaps??(loadingSnowMaps=new HashSet<int>())).Add(map.uniqueID);
    }
   } catch { errors++; }
   finally { currentSnowExposeMap=null; }
  }
  static void SnowByteArrayBegin() { }
  static void SnowByteArrayEnd(ref byte[] __0,string __1) {
   if(currentSnowExposeMap==null||__1!="depthGrid") return;
   try {
    ulong hash=14695981039346656037UL;
    if(__0!=null) foreach(byte value in __0) { hash^=value; hash*=1099511628211UL; }
    snowBytes.Add(new SnowBytes { Phase=Scribe.mode==LoadSaveMode.Saving?"save.bytes":"load.bytes",
     Time=DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff"),Map=currentSnowExposeMap.uniqueID,
     Tick=Find.TickManager?.TicksGame??0,Length=__0?.Length??-1,Hash=hash });
    if(snowBytes.Count>24) snowBytes.RemoveAt(0);
   } catch { errors++; }
  }
  static void MapLoadingBegin(Map __instance) {
   if(__instance!=null) (loadingSnowMaps??(loadingSnowMaps=new HashSet<int>())).Add(__instance.uniqueID);
   CaptureSnow(__instance,"load.before-finalize");
  }
  static void MapLoadingEnd(Map __instance) {
   try { CaptureSnow(__instance,"load.after-finalize"); }
   finally { if(__instance!=null) loadingSnowMaps?.Remove(__instance.uniqueID); }
  }
  static void SnowChangeBegin(SnowGrid __instance,IntVec3 __0,float __1,out SnowState __state) {
   __state=default;
   if((loadingSnowMaps==null||loadingSnowMaps.Count==0)&&!Active) return;
   try {
    var map=(Map)SnowMap.GetValue(__instance); if(map==null||!__0.InBounds(map)) return;
    bool loading=loadingSnowMaps?.Contains(map.uniqueID)==true;
    if(!loading&&!Active) return;
    __state=new SnowState { Valid=true,Map=map,Cell=__0,Before=__instance.GetDepth(__0),
     Argument=__1,Rand=loading?0:RandState() };
   } catch { errors++; }
  }
  static string SnowCallPath() {
   var frames=new StackTrace(2,false).GetFrames();
   if(frames==null) return "-";
   var parts=new List<string>();
   foreach(var frame in frames) {
    var method=frame.GetMethod(); var type=method?.DeclaringType;
    if(method==null||type==typeof(Probe)||type?.FullName?.StartsWith("HarmonyLib.")==true) continue;
    parts.Add((type?.FullName??"?")+"."+method.Name);
    if(parts.Count>=8) break;
   }
   return string.Join(" > ",parts);
  }
  static void SnowChangeEnd(SnowGrid __instance,MethodBase __originalMethod,SnowState __state) {
   if(!__state.Valid) return;
   try {
    float after=__instance.GetDepth(__state.Cell); if(after==__state.Before) return;
    bool loading=loadingSnowMaps?.Contains(__state.Map.uniqueID)==true;
    var row=new Row { Event="snow.change",Map=__state.Map.uniqueID,
     Tick=Find.TickManager?.TicksGame??0,X=__state.Cell.x,Z=__state.Cell.z,
     RandBefore=__state.Rand,RandAfter=loading?0:RandState(),
     Detail=__originalMethod.Name+" arg="+__state.Argument.ToString("R",CultureInfo.InvariantCulture)+
      " before="+__state.Before.ToString("R",CultureInfo.InvariantCulture)+
      " after="+after.ToString("R",CultureInfo.InvariantCulture),
     CallStack=SnowCallPath() };
    if(loading) {
     loadSnowRows.Add(row);
     if(loadSnowRows.Count>16384) loadSnowRows.RemoveAt(0);
    } else Add(row);
   } catch { errors++; }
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
  static void JobStart(Pawn ___pawn,Job __0) { JobRow(___pawn,"job.start",__0); }
  static void JobEnd(Pawn ___pawn,JobCondition __0) { JobRow(___pawn,"job.end",___pawn?.CurJob,__0.ToString()); }
  static void JobRow(Pawn pawn,string eventName,Job job,string condition=null) {
   if(!Track(pawn)) return;
   try {
    var pos=pawn.Position;
    bool doBill=job?.def?.defName=="DoBill";
    Add(new Row {Event=eventName,Map=pawn.Map.uniqueID,Tick=Find.TickManager.TicksGame,
     Pawn=pawn.thingIDNumber,Name=pawn.Name?.ToStringShort??pawn.def?.defName,
     Job=job?.def?.defName,JobId=job?.loadID??0,TargetId=job?.targetA.Thing?.thingIDNumber??0,
     X=pos.x,Z=pos.z,Duty=pawn.mindState?.duty?.def?.defName,Condition=condition,
     Detail=doBill?SafeBillDetail(pawn,job):null,
     CallStack=doBill&&condition==JobCondition.Incompletable.ToString()?Environment.StackTrace:null});
   } catch { errors++; }
  }
  static string ThingDetail(Thing thing) {
   if(thing==null) return "null";
   var pos=thing.Position;
   return thing.def?.defName+"#"+thing.thingIDNumber+"@"+pos.x+","+pos.z+
    ":map="+(thing.Map?.uniqueID??0)+":spawned="+thing.Spawned+
    ":destroyed="+thing.Destroyed+":stack="+thing.stackCount;
  }
  static string TargetDetail(LocalTargetInfo target) => target.HasThing?ThingDetail(target.Thing):
   target.IsValid?"cell="+target.Cell.x+","+target.Cell.z:"invalid";
  static string QueueDetail(List<LocalTargetInfo> targets) {
   if(targets==null) return "null";
   var parts=new List<string>();
   for(int i=0;i<targets.Count&&i<5;i++) parts.Add(TargetDetail(targets[i]));
   return targets.Count+"["+string.Join(";",parts)+(targets.Count>5?";...":"")+"]";
  }
  static string SafeBillDetail(Pawn pawn,Job job) {
   try { return BillDetail(pawn,job); }
   catch(Exception ex) { errors++; return "snapshot-error="+ex.GetType().Name; }
  }
  static string BillDetail(Pawn pawn,Job job) {
   var bill=job.bill;
   var driver=pawn.jobs?.curDriver;
   return "bill="+(bill==null?"null":bill.GetType().Name+":"+bill.recipe?.defName+":"+bill)+
    " giver="+ThingDetail(job.targetA.Thing)+
    " targetB="+TargetDetail(job.targetB)+" targetC="+TargetDetail(job.targetC)+
    " queueA="+QueueDetail(job.targetQueueA)+" queueB="+QueueDetail(job.targetQueueB)+
    " counts="+(job.countQueue==null?"null":string.Join(",",job.countQueue))+
    " carry="+ThingDetail(pawn.carryTracker?.CarriedThing)+
    " workGiver="+job.workGiverDef?.defName+
    " driver="+driver?.GetType().Name+" toil="+(driver==null?"?":DriverToilIndex?.GetValue(driver)?.ToString()??"?");
  }
  internal static void Reset() {
   if(enabled) Add(new Row {Event="game.finalize",Tick=Find.TickManager?.TicksGame??0});
   RealDiningProbe.Reset(); ProjectileProbe.Reset();
  }
  internal static void JoinPointCheckpoint() {
   if(!enabled||dumping) return; dumping=true;
   try {
    Add(new Row {Event="joinpoint.begin",Tick=Find.TickManager?.TicksGame??0});
    ProjectileProbe.MarkJoinPoint();
    var dir=Path.Combine(GenFilePaths.SaveDataFolderPath,"DesyncDiagnostics");
    Directory.CreateDirectory(dir);
    var stamp=DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff");
    ProjectileProbe.DumpState(dir,stamp,"host.joinpoint");
    // The host never opens a DesyncedWindow, so without these its journals are lost
    // and a desync can only be read from the joiner's side.
    SaveEvents(Path.Combine(dir,"Events-"+stamp+".tsv"));
    ProjectileProbe.DumpEvents(dir,stamp);
    RealDiningProbe.Dump(dir,stamp);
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
    RealDiningProbe.Dump(dir,stamp);
    ProjectileProbe.Dump(dir,stamp);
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
    writer.WriteLine("seq\tmap\ttick\tevent\tpawn\tname\tjob\tjobId\ttargetId\tx\tz\tduty\tcondition\tgasType\tamount\trawBefore\trawAfter\tnorth\teast\tsouth\twest\torderBefore\torderAfter\tcycle\trandBefore\trandAfter\tdetail\tcallStack");
    int first=(next-count+Capacity)%Capacity;
    for(int i=0;i<count;i++) {
     var row=rows[(first+i)%Capacity];
     writer.WriteLine(string.Join("\t",new object[]{total-count+i,row.Map,row.Tick,row.Event,row.Pawn,Clean(row.Name),Clean(row.Job),row.JobId,row.TargetId,row.X,row.Z,Clean(row.Duty),Clean(row.Condition),row.GasType,row.Amount,row.RawBefore,row.RawAfter,row.North,row.East,row.South,row.West,row.BeforeOrder,row.AfterOrder,row.Cycle,row.RandBefore,row.RandAfter,Clean(row.Detail),Clean(row.CallStack)}));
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
  static void SaveSnowSnapshots(string path) {
   foreach(var map in Find.Maps) CaptureSnow(map,"dump");
   using(var writer=new StreamWriter(path)) {
    writer.WriteLine("# DesyncDiagnostics "+Version+" snow snapshots; omitted cells have zero depth");
    writer.WriteLine("snapshot\tphase\ttimeUtc\tmap\ttick\twidth\theight\thash\tindex\tx\tz\tdepth");
    for(int s=0;s<snowSnapshots.Count;s++) {
     var snap=snowSnapshots[s]; ulong hash=14695981039346656037UL;
     for(int i=0;i<snap.Depth.Length;i++) {
      hash^=(uint)BitConverter.SingleToInt32Bits(snap.Depth[i]); hash*=1099511628211UL;
     }
     string common=s+"\t"+snap.Phase+"\t"+snap.Time+"\t"+snap.Map+"\t"+snap.Tick+
      "\t"+snap.Width+"\t"+snap.Height+"\t"+hash;
     writer.WriteLine(common+"\t-1\t-1\t-1\t0");
     for(int i=0;i<snap.Depth.Length;i++) if(snap.Depth[i]!=0f) {
      int x=i%snap.Width,z=i/snap.Width;
      writer.WriteLine(common+"\t"+i+"\t"+x+"\t"+z+"\t"+
       snap.Depth[i].ToString("R",CultureInfo.InvariantCulture));
     }
    }
   }
  }
  static void SaveSnowBytes(string path) {
   using(var writer=new StreamWriter(path)) {
    writer.WriteLine("# DesyncDiagnostics "+Version+" raw snow-grid bytes after DataExposeUtility.LookByteArray");
    writer.WriteLine("phase\ttimeUtc\tmap\ttick\tlength\tfnv64");
    foreach(var item in snowBytes)
     writer.WriteLine(item.Phase+"\t"+item.Time+"\t"+item.Map+"\t"+item.Tick+
      "\t"+item.Length+"\t"+item.Hash);
   }
  }
  static void SaveSnowLoadEvents(string path) {
   using(var writer=new StreamWriter(path)) {
    writer.WriteLine("# DesyncDiagnostics "+Version+" snow changes during Map.FinalizeLoading; retained="+loadSnowRows.Count);
    writer.WriteLine("map\ttick\tx\tz\tdetail\tcallPath");
    foreach(var row in loadSnowRows)
     writer.WriteLine(row.Map+"\t"+row.Tick+"\t"+row.X+"\t"+row.Z+"\t"+
      Clean(row.Detail)+"\t"+Clean(row.CallStack));
   }
  }
  static void SaveSnowPatches(string path) {
   using(var writer=new StreamWriter(path)) {
    foreach(var method in new[] {
     AccessTools.Method(typeof(SnowGrid),"ExposeData"),
     AccessTools.Method(typeof(SnowGrid),"AddDepth"),
     AccessTools.Method(typeof(SnowGrid),"SetDepth"),
     AccessTools.Method(typeof(SnowGrid),"CheckVisualOrPathCostChange"),
     AccessTools.Method(typeof(Map),"FinalizeLoading") }) {
     if(method==null) continue;
     writer.WriteLine(method.DeclaringType.FullName+"."+method.Name);
     var info=Harmony.GetPatchInfo(method); if(info==null) continue;
     foreach(var patch in info.Prefixes) writer.WriteLine("  prefix "+patch.owner+" "+patch.PatchMethod?.DeclaringType?.FullName+"."+patch.PatchMethod?.Name);
     foreach(var patch in info.Postfixes) writer.WriteLine("  postfix "+patch.owner+" "+patch.PatchMethod?.DeclaringType?.FullName+"."+patch.PatchMethod?.Name);
     foreach(var patch in info.Transpilers) writer.WriteLine("  transpiler "+patch.owner+" "+patch.PatchMethod?.DeclaringType?.FullName+"."+patch.PatchMethod?.Name);
     foreach(var patch in info.Finalizers) writer.WriteLine("  finalizer "+patch.owner+" "+patch.PatchMethod?.DeclaringType?.FullName+"."+patch.PatchMethod?.Name);
    }
   }
  }
  static void SaveEnvironmentPatches(string path) {
   using(var writer=new StreamWriter(path)) {
    foreach(var name in new[] {"SteadyEnvironmentEffectsTick","DoCellSteadyEffects","AddFallenSnowAt","AddFallenSandAt","TryDoDeteriorate"}) {
     var method=AccessTools.Method(typeof(SteadyEnvironmentEffects),name);
     writer.WriteLine(name);
     if(method==null) { writer.WriteLine("  missing"); continue; }
     var info=Harmony.GetPatchInfo(method);
     if(info==null) { writer.WriteLine("  no patches"); continue; }
     foreach(var patch in info.Prefixes) writer.WriteLine("  prefix "+patch.owner+" "+patch.PatchMethod?.DeclaringType?.FullName+"."+patch.PatchMethod?.Name);
     foreach(var patch in info.Postfixes) writer.WriteLine("  postfix "+patch.owner+" "+patch.PatchMethod?.DeclaringType?.FullName+"."+patch.PatchMethod?.Name);
     foreach(var patch in info.Transpilers) writer.WriteLine("  transpiler "+patch.owner+" "+patch.PatchMethod?.DeclaringType?.FullName+"."+patch.PatchMethod?.Name);
     foreach(var patch in info.Finalizers) writer.WriteLine("  finalizer "+patch.owner+" "+patch.PatchMethod?.DeclaringType?.FullName+"."+patch.PatchMethod?.Name);
    }
   }
  }
 }
}
