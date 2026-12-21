using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using HarmonyLib;
using Multiplayer.API;
using RimWorld;
using Verse;

namespace DesyncDiagnostics {
 // Observe values returned by the game's existing movement calls; never recalculate a stat.
 internal static class MovementInputsProbe {
  const string Owner="simone.desyncdiagnostics.movementinputs";
  const int Capacity=65536, PerTickLimit=256, DetailLimit=12000, HediffLimit=64;
  struct Row { internal long Seq; internal int Tick,Map,Pawn; internal string Detail; }
  struct MoveState { internal bool Valid,PreviousActive; internal Pawn PreviousPawn,Pawn; internal StringBuilder PreviousDetails; internal int PreviousStatDepth,Tick,Map; }
  struct StatState { internal bool Valid; internal string Name,Before; internal int Stale; }
  struct CapState { internal bool Valid; internal string Name,Before; }
  struct ValueState { internal bool Valid; internal float Before; }
  static readonly Row[] rows=new Row[Capacity];
  static int next,count,budgetTick=int.MinValue,tickRows; static long total,errors,skipped,truncated; static int partHooks,partHookFailures; static bool installed,writing;
  [ThreadStatic] static bool inMovement;
  [ThreadStatic] static Pawn movementPawn;
  [ThreadStatic] static StringBuilder details;
  [ThreadStatic] static int statDepth;
  static readonly FieldInfo WorkerStat=AccessTools.Field(typeof(StatWorker),"stat");
  static readonly FieldInfo StatCache=AccessTools.Field(typeof(StatWorker),"temporaryStatCache");
  static readonly FieldInfo CapacityCache=AccessTools.Field(typeof(PawnCapacitiesHandler),"cachedCapacityLevels");
  static readonly FieldInfo CapacityPawn=AccessTools.Field(typeof(PawnCapacitiesHandler),"pawn");
  static readonly FieldInfo CachedPain=AccessTools.Field(typeof(HediffSet),"cachedPain");
  static readonly FieldInfo HealthState=AccessTools.Field(typeof(Pawn_HealthTracker),"healthState");
  static readonly FieldInfo Severity=AccessTools.Field(typeof(Hediff),"severityInt");
  static readonly FieldInfo DebugMove=AccessTools.Field(typeof(Pawn),"debugMaxMoveSpeed");
  static readonly Type CacheElement=AccessTools.Inner(typeof(PawnCapacitiesHandler),"CacheElement");
  static readonly FieldInfo CapacityStatus=CacheElement==null?null:AccessTools.Field(CacheElement,"status");
  static readonly FieldInfo CapacityValue=CacheElement==null?null:AccessTools.Field(CacheElement,"value");
  static bool Active => installed&&!writing&&PathProgressProbe.Capturing;
  static string F(float value)=>value.ToString("R",CultureInfo.InvariantCulture)+"/"+BitConverter.SingleToInt32Bits(value).ToString("x8");
  static void Append(string value) { if(details==null)return; if(details.Length+value.Length+1>DetailLimit) { truncated++; return; } if(details.Length>0)details.Append(';'); details.Append(value); }
  static void Add(Row r) { if(r.Tick!=budgetTick) {budgetTick=r.Tick;tickRows=0;} if(tickRows++>=PerTickLimit) {skipped++;return;} r.Seq=total++; rows[next]=r; next=(next+1)%Capacity; if(count<Capacity)count++; }
  internal static void Install() {
   var h=new Harmony(Owner);
   Hook(h,AccessTools.DeclaredMethod(typeof(Pawn),"TicksPerMove",new[]{typeof(bool)}),nameof(MoveBegin),nameof(MoveEnd),nameof(MoveFinalizer));
   Hook(h,AccessTools.DeclaredMethod(typeof(StatWorker),"GetValue",new[]{typeof(Thing),typeof(bool),typeof(int)}),nameof(StatBegin),nameof(StatEnd),nameof(StatFinalizer));
   Hook(h,AccessTools.DeclaredMethod(typeof(PawnCapacitiesHandler),"GetLevel",new[]{typeof(PawnCapacityDef)}),nameof(CapBegin),nameof(CapEnd));
   Hook(h,AccessTools.DeclaredMethod(typeof(StatWorker),"GetValueUnfinalized",new[]{typeof(StatRequest),typeof(bool)}),null,nameof(UnfinalizedEnd));
   Hook(h,AccessTools.DeclaredMethod(typeof(StatWorker),"FinalizeValue",new[]{typeof(StatRequest),typeof(float).MakeByRefType(),typeof(bool)}),nameof(FinalizeBegin),nameof(FinalizeEnd));
   Hook(h,AccessTools.PropertyGetter(typeof(Hediff),"Severity"),null,nameof(SeverityEnd));
   Hook(h,AccessTools.DeclaredMethod(typeof(RoofGrid),"Roofed",new[]{typeof(IntVec3)}),null,nameof(RoofEnd));
   Hook(h,AccessTools.PropertyGetter(typeof(WeatherManager),"CurMoveSpeedMultiplier"),null,nameof(WeatherEnd));
   Hook(h,AccessTools.DeclaredMethod(typeof(GlowGrid),"GroundGlowAt",new[]{typeof(IntVec3),typeof(bool),typeof(bool)}),null,nameof(GroundGlowEnd));
   Hook(h,AccessTools.DeclaredMethod(typeof(GlowGrid),"GetAccumulatedGlowAt",new[]{typeof(int),typeof(bool)}),null,nameof(AccumulatedGlowEnd));
   Hook(h,AccessTools.PropertyGetter(typeof(SkyManager),"CurSkyGlow"),null,nameof(SkyGlowEnd));
   InstallStatParts(h);
   installed=true;
   Log.Message("[DesyncDiagnostics] "+Probe.Version+" movement-input hooks installed; statCache="+(StatCache!=null)+" capacityCache="+(CapacityCache!=null)+" severity="+(Severity!=null)+" statPartHooks="+partHooks+" statPartFailures="+partHookFailures+".");
  }
  static void InstallStatParts(Harmony h) {
   var seen=new HashSet<MethodInfo>();
   foreach(var stat in new[]{StatDefOf.MoveSpeed,StatDefOf.CrawlSpeed}) {
    if(stat?.parts==null)continue;
    foreach(var part in stat.parts) try {
     if(part==null)continue;
     var method=part.GetType().GetMethod("TransformValue",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,null,new[]{typeof(StatRequest),typeof(float).MakeByRefType()},null);
     if(method==null||method.IsAbstract) {partHookFailures++;Log.Warning("[DesyncDiagnostics] movement stat-part method unavailable: "+part.GetType().FullName);continue;}
     if(!seen.Add(method))continue;
     Hook(h,method,nameof(PartBegin),nameof(PartEnd));partHooks++;
    } catch(Exception ex) {partHookFailures++;Log.Warning("[DesyncDiagnostics] movement stat-part hook failed: "+part?.GetType().FullName+": "+ex);}
   }
  }
  static void Hook(Harmony h,MethodInfo method,string prefix,string postfix,string finalizer=null) {
   if(method==null)throw new MissingMethodException("movement-input hook "+(prefix??postfix));
   h.Patch(method,prefix:prefix==null?null:new HarmonyMethod(typeof(MovementInputsProbe),prefix){priority=Priority.First},postfix:postfix==null?null:new HarmonyMethod(typeof(MovementInputsProbe),postfix){priority=Priority.Last},finalizer:finalizer==null?null:new HarmonyMethod(typeof(MovementInputsProbe),finalizer){priority=Priority.Last});
  }
  static string PawnState(Pawn p) {
   var b=new StringBuilder(); b.Append("healthState=").Append(p.health==null?"none":HealthState?.GetValue(p.health)?.ToString()??"unknown");
   var cachedPain=p.health?.hediffSet==null?null:CachedPain?.GetValue(p.health.hediffSet);
   b.Append(",painCache=").Append(cachedPain is float pain?F(pain):"unavailable");
   if(p.health?.capacities!=null) {
    b.Append(",movingCache=").Append(CapacityCacheState(p.health.capacities,PawnCapacityDefOf.Moving));
    b.Append(",consciousnessCache=").Append(CapacityCacheState(p.health.capacities,PawnCapacityDefOf.Consciousness));
   }
   b.Append(",debugMax=").Append(DebugMove?.GetValue(p)?.ToString()??"unknown");
   var held=p.carryTracker?.CarriedThing; b.Append(",carried=").Append(held?.def?.defName??"none").Append('#').Append(held?.thingIDNumber??0);
   var list=p.health?.hediffSet?.hediffs; int count=list?.Count??0; b.Append(",hediffs=").Append(count).Append(':');
   for(int i=0;i<count&&i<HediffLimit;i++) {var x=list[i];if(i>0)b.Append('|');b.Append(x?.def?.defName??"null").Append('#').Append(x?.loadID??0).Append('@').Append(x?.Part?.def?.defName??"whole").Append(':'); var raw=x==null?null:Severity?.GetValue(x);b.Append(raw is float v?F(v):"unknown");}
   if(count>HediffLimit)b.Append("|truncated"); return b.ToString();
  }
  static void MoveBegin(Pawn __instance,bool diagonal,ref MoveState __state) {
   __state=default;if(!Active||__instance==null)return;
   try {__state=new MoveState {Valid=true,PreviousActive=inMovement,PreviousPawn=movementPawn,PreviousDetails=details,PreviousStatDepth=statDepth,Pawn=__instance,Tick=Find.TickManager?.TicksGame??-1,Map=__instance.MapHeld?.uniqueID??0};
    var initial=new StringBuilder(); initial.Append("direction=").Append(diagonal?"diagonal":"cardinal").Append(";pawnState=").Append(PawnState(__instance));
    inMovement=true;movementPawn=__instance;statDepth=0;details=initial;
   } catch {errors++;__state=default;}
  }
  static void MoveEnd(float __result,MoveState __state) {
   if(!__state.Valid)return;try {Append("ticksPerMove="+F(__result));Add(new Row {Tick=__state.Tick,Map=__state.Map,Pawn=__state.Pawn.thingIDNumber,Detail=details?.ToString()});}catch{errors++;}
  }
  static Exception MoveFinalizer(Exception __exception,MoveState __state) {if(__state.Valid){inMovement=__state.PreviousActive;movementPawn=__state.PreviousPawn;details=__state.PreviousDetails;statDepth=__state.PreviousStatDepth;}return __exception;}
  static string StatCacheState(StatWorker worker,Thing thing) {
   if(StatCache?.GetValue(worker) is not IDictionary cache)return "unavailable";
   if(!cache.Contains(thing))return "absent";
   return cache[thing] is StatCacheEntry e?"value="+F(e.statValue)+",tick="+e.gameTick:"unknown";
  }
  static void StatBegin(StatWorker __instance,Thing thing,int cacheStaleAfterTicks,ref StatState __state) {
   __state=default;if(!inMovement||thing!=movementPawn)return;
   try {var def=WorkerStat?.GetValue(__instance) as StatDef;if(def!=StatDefOf.MoveSpeed&&def!=StatDefOf.CrawlSpeed)return;
    __state=new StatState {Valid=true,Name=def.defName,Before=StatCacheState(__instance,thing),Stale=cacheStaleAfterTicks};statDepth++;
   }catch{errors++;__state=default;}
  }
  static void StatEnd(StatWorker __instance,Thing thing,float __result,StatState __state) {if(!__state.Valid)return;try{Append("stat="+__state.Name+",result="+F(__result)+",staleAfter="+__state.Stale+",cacheBefore="+__state.Before+",cacheAfter="+StatCacheState(__instance,thing));}catch{errors++;}}
  static Exception StatFinalizer(Exception __exception,StatState __state) {if(__state.Valid&&statDepth>0)statDepth--;return __exception;}
  static string CapacityCacheState(PawnCapacitiesHandler handler,PawnCapacityDef def) {
   var map=CapacityCache?.GetValue(handler);if(map==null)return "absent";
   var field=AccessTools.Field(map.GetType(),"values");if(field?.GetValue(map) is not IList list||def.index<0||def.index>=list.Count)return "unavailable";
   var entry=list[def.index];if(entry==null)return "null";var value=CapacityValue?.GetValue(entry);
   return "status="+(CapacityStatus?.GetValue(entry)?.ToString()??"unknown")+",value="+(value is float f?F(f):"unknown");
  }
  static void CapBegin(PawnCapacitiesHandler __instance,PawnCapacityDef capacity,ref CapState __state) {
   __state=default;if(!inMovement||statDepth==0||capacity==null)return;
   try {var p=CapacityPawn?.GetValue(__instance) as Pawn;__state=new CapState {Valid=true,Name=capacity.defName+"@"+(p?.thingIDNumber??0),Before=CapacityCacheState(__instance,capacity)};}catch{errors++;__state=default;}
  }
  static void CapEnd(PawnCapacitiesHandler __instance,PawnCapacityDef capacity,float __result,CapState __state) {if(!__state.Valid)return;try{Append("capacity="+__state.Name+",result="+F(__result)+",cacheBefore="+__state.Before+",cacheAfter="+CapacityCacheState(__instance,capacity));}catch{errors++;}}
  static bool IsMovementWorker(StatWorker worker) { var def=WorkerStat?.GetValue(worker) as StatDef; return def==StatDefOf.MoveSpeed||def==StatDefOf.CrawlSpeed; }
  static void UnfinalizedEnd(StatWorker __instance,float __result) {if(!inMovement||statDepth==0)return;try{if(IsMovementWorker(__instance))Append("statUnfinalized="+F(__result));}catch{errors++;}}
  static void FinalizeBegin(StatWorker __instance,float val,ref ValueState __state) {__state=default;if(!inMovement||statDepth==0)return;try{if(IsMovementWorker(__instance))__state=new ValueState {Valid=true,Before=val};}catch{errors++;}}
  static void FinalizeEnd(float val,ValueState __state) {if(!__state.Valid)return;try{Append("statFinalize="+F(__state.Before)+"->"+F(val));}catch{errors++;}}
  static void PartBegin(float val,ref ValueState __state) {__state=default;if(inMovement&&statDepth>0)__state=new ValueState {Valid=true,Before=val};}
  static void PartEnd(StatPart __instance,float val,ValueState __state) {if(!__state.Valid)return;try{Append("part="+__instance?.GetType().FullName+"@"+__instance?.parentStat?.defName+":"+F(__state.Before)+"->"+F(val));}catch{errors++;}}
  static void SeverityEnd(Hediff __instance,float __result) {if(!inMovement||statDepth==0)return;try{Append("severity="+(__instance?.def?.defName??"null")+"#"+(__instance?.loadID??0)+":"+F(__result));}catch{errors++;}}
  static void RoofEnd(RoofGrid __instance,IntVec3 c,bool __result) {if(!inMovement)return;try{if(movementPawn?.MapHeld?.roofGrid==__instance&&movementPawn.Position==c)Append("roofed="+__result);}catch{errors++;}}
  static void GroundGlowEnd(GlowGrid __instance,IntVec3 c,bool ignoreCavePlants,bool ignoreSky,float __result) {if(!inMovement||statDepth==0)return;try{if(movementPawn?.MapHeld?.glowGrid==__instance)Append("groundGlow="+c.x+":"+c.z+",ignoreCave="+ignoreCavePlants+",ignoreSky="+ignoreSky+",result="+F(__result));}catch{errors++;}}
  static void AccumulatedGlowEnd(GlowGrid __instance,int index,bool ignoreCavePlants,UnityEngine.Color32 __result) {if(!inMovement||statDepth==0)return;try{if(movementPawn?.MapHeld?.glowGrid==__instance)Append("accumulatedGlow=index="+index+",ignoreCave="+ignoreCavePlants+",rgba="+__result.r+":"+__result.g+":"+__result.b+":"+__result.a);}catch{errors++;}}
  static void SkyGlowEnd(SkyManager __instance,float __result) {if(!inMovement||statDepth==0)return;try{if(movementPawn?.MapHeld?.skyManager==__instance)Append("skyGlow="+F(__result));}catch{errors++;}}
  static void WeatherEnd(WeatherManager __instance,float __result) {if(!inMovement)return;try{if(movementPawn?.MapHeld?.weatherManager!=__instance)return;Append("weather="+__instance.lastWeather?.defName+":"+F(__instance.lastWeather?.moveSpeedMultiplier??0)+"->"+__instance.curWeather?.defName+":"+F(__instance.curWeather?.moveSpeedMultiplier??0)+",age="+__instance.curWeatherAge+",result="+F(__result));}catch{errors++;}}
  internal static void Write(string dir,string stamp) {if(!installed||writing)return;writing=true;try{using(var w=new StreamWriter(Path.Combine(dir,"MovementInputs-"+stamp+".tsv"))){
   w.WriteLine("# DesyncDiagnostics "+Probe.Version+" captured="+total+" retained="+count+" evicted="+(total-count)+" errors="+errors+" skipped="+skipped+" truncated="+truncated+" statPartHooks="+partHooks+" statPartFailures="+partHookFailures+" perTickLimit="+PerTickLimit+" detailLimit="+DetailLimit);
   w.WriteLine("seq\ttick\tmap\tpawn\tdetail");int first=(next-count+Capacity)%Capacity;for(int i=0;i<count;i++){var r=rows[(first+i)%Capacity];w.WriteLine(r.Seq+"\t"+r.Tick+"\t"+r.Map+"\t"+r.Pawn+"\t"+(r.Detail??"-").Replace('\t',' ').Replace('\r',' ').Replace('\n',' '));}
  }}finally{writing=false;}}
 }
}
