using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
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
 // Reads cache fields and records existing calls; never requests or invalidates a capacity or pain value.
 internal static class CapacityTimelineProbe {
  const string Owner="simone.desyncdiagnostics.capacitytimeline";
  const int HeadCapacity=4096,TailCapacity=65536,CheckpointCapacity=8192,PerTickLimit=2048,LoadingTickLimit=16384,PawnLimitPerMap=1024,HediffLimit=64,StackFrames=14;
  struct Row { internal long Seq; internal int Tick,Map,Pawn,Thread; internal string Event,Context,Before,After,Detail,Stack; }
  struct CacheState { internal string Status,Value; public override string ToString()=>"status="+(Status??"unavailable")+",value="+(Value??"unavailable"); }
  struct CallState { internal bool Valid; internal Pawn Pawn; internal PawnCapacityDef Capacity; internal CacheState Before; internal string Context; internal int Tick,Map,Thread; }
  struct CalcState { internal bool Valid,Root; internal Pawn Pawn,PreviousPawn; internal PawnCapacityDef Capacity,PreviousCapacity; internal int Tick,Map,Thread; internal string Context,Hediffs; }
  struct PainState { internal bool Valid,Scoped; internal Pawn Pawn,PreviousPawn; internal int Tick,Map,Thread; internal string Context,Before; }
  struct PartState { internal bool Valid; internal Pawn Pawn; internal string Part,Context,Capacity; internal int Tick,Map,Thread; }
  static readonly List<Row> head=new List<Row>(HeadCapacity); static readonly Row[] tail=new Row[TailCapacity], checkpoints=new Row[CheckpointCapacity];
  static readonly Dictionary<string,string> lastRead=new Dictionary<string,string>(); static readonly object gate=new object();
  static int tailNext,tailCount,checkpointNext,checkpointCount,mainThread,budgetTick=int.MinValue,tickRows,stackTick=int.MinValue,stackOrdinal,painStackTick=int.MinValue,painStackOrdinal,generation;
  static long total,checkpointTotal,errors,skipped,stackSkipped,painStackSkipped,seenOverflow; static bool installed,writing;
  [ThreadStatic] static int movingDepth,painDepth; [ThreadStatic] static Pawn movingPawn,painPawn; [ThreadStatic] static PawnCapacityDef activeCapacity;
  static readonly FieldInfo HandlerPawn=AccessTools.Field(typeof(PawnCapacitiesHandler),"pawn");
  static readonly FieldInfo CapacityCache=AccessTools.Field(typeof(PawnCapacitiesHandler),"cachedCapacityLevels");
  static readonly Type CacheElement=AccessTools.Inner(typeof(PawnCapacitiesHandler),"CacheElement");
  static readonly FieldInfo CacheStatus=CacheElement==null?null:AccessTools.Field(CacheElement,"status"),CacheValue=CacheElement==null?null:AccessTools.Field(CacheElement,"value");
  static readonly FieldInfo Severity=AccessTools.Field(typeof(Hediff),"severityInt");
  static readonly FieldInfo CachedPain=AccessTools.Field(typeof(HediffSet),"cachedPain");
  static readonly FieldInfo LongEvent=AccessTools.Field(typeof(LongEventHandler),"currentEvent");
  static readonly Type MpType=AccessTools.TypeByName("Multiplayer.Client.Multiplayer");
  static readonly FieldInfo Reloading=MpType==null?null:AccessTools.Field(MpType,"reloading");
  static readonly PropertyInfo Ticking=MpType==null?null:AccessTools.Property(MpType,"Ticking"),Executing=MpType==null?null:AccessTools.Property(MpType,"ExecutingCmds");
  static bool Eligible {
   get { if(!installed||writing||Current.Game==null||!MP.IsInMultiplayer)return false;
    if(Thread.CurrentThread.ManagedThreadId==mainThread)return true;
    try{return Scribe.mode!=LoadSaveMode.Inactive||LongEvent?.GetValue(null)!=null;}catch{return false;}
   }
  }
  static int Tick { get { try{return Find.TickManager?.TicksGame??-1;}catch{return -1;} } }
  static string F(float x)=>x.ToString("R",CultureInfo.InvariantCulture)+"/"+BitConverter.SingleToInt32Bits(x).ToString("x8");
  static string Context() { try{return "gen="+Volatile.Read(ref generation)+";mp="+MP.IsInMultiplayer+";interface="+MP.InInterface+";ticking="+(Ticking?.GetValue(null)?.ToString()??"unknown")+";command="+(Executing?.GetValue(null)?.ToString()??"unknown")+";reloading="+(Reloading?.GetValue(null)?.ToString()??"unknown")+";scribe="+Scribe.mode+";longEvent="+(LongEvent?.GetValue(null)!=null)+";mainThread="+(Thread.CurrentThread.ManagedThreadId==mainThread); }catch{return "context-error";} }
  static int Map(Pawn p) {try{return p?.MapHeld?.uniqueID??0;}catch{return 0;}}
  static CacheState Cache(PawnCapacitiesHandler handler,PawnCapacityDef def) {
   if(handler==null||def==null)return new CacheState {Status="no-handler"};
   var map=CapacityCache?.GetValue(handler);if(map==null)return new CacheState {Status="absent"};
   if(AccessTools.Field(map.GetType(),"values")?.GetValue(map) is not IList list||def.index<0||def.index>=list.Count)return new CacheState {Status="unavailable"};
   var entry=list[def.index];if(entry==null)return new CacheState {Status="null"};var value=CacheValue?.GetValue(entry);
   return new CacheState {Status=CacheStatus?.GetValue(entry)?.ToString()??"unknown",Value=value is float f?F(f):"unknown"};
  }
  static string PainCache(HediffSet set) {var v=set==null?null:CachedPain?.GetValue(set);return v is float f?F(f):"unavailable";}
  static string Health(Pawn p) {
   var list=p?.health?.hediffSet?.hediffs; if(list==null)return "hediffs=unavailable";
   var b=new StringBuilder();b.Append("hediffs=").Append(list.Count).Append(':');
   for(int i=0;i<list.Count&&i<HediffLimit;i++){var x=list[i];if(i>0)b.Append('|');if(x==null){b.Append("null");continue;}
    var raw=Severity?.GetValue(x);var part=x.Part;b.Append(x.def?.defName).Append('#').Append(x.loadID).Append('@').Append(part?.def?.defName??"whole").Append(':').Append(part?.customLabel??"-").Append(":age=").Append(x.ageTicks).Append(":severity=").Append(raw is float f?F(f):"unknown");}
   if(list.Count>HediffLimit)b.Append("|truncated");return b.ToString();
  }
  static string Stack(int tick,bool pain=false) {
   bool capture;lock(gate){if(pain){if(tick!=painStackTick){painStackTick=tick;painStackOrdinal=0;}int n=++painStackOrdinal;capture=n<=128||(n>128&&(n&(n-1))==0);if(!capture)painStackSkipped++;}
    else {if(tick!=stackTick){stackTick=tick;stackOrdinal=0;}int n=++stackOrdinal;capture=n<=64||(n>64&&(n&(n-1))==0);if(!capture)stackSkipped++;}}
   if(!capture)return "sampled-out";
   try {var frames=new StackTrace(2,false).GetFrames();if(frames==null)return "unavailable";var b=new StringBuilder();for(int i=0;i<frames.Length&&i<StackFrames;i++){var m=frames[i].GetMethod();if(i>0)b.Append('|');b.Append(m?.DeclaringType?.FullName).Append('.').Append(m?.Name);}return b.ToString();}catch{return "stack-error";}
  }
  static void Add(Row r,bool checkpoint=false) {
   lock(gate){
    if(checkpoint){r.Seq=checkpointTotal++;checkpoints[checkpointNext]=r;checkpointNext=(checkpointNext+1)%CheckpointCapacity;if(checkpointCount<CheckpointCapacity)checkpointCount++;return;}
    if(r.Tick!=budgetTick){budgetTick=r.Tick;tickRows=0;}bool loading=r.Tick<0||(r.Context!=null&&(r.Context.Contains("reloading=True")||r.Context.Contains("longEvent=True")||r.Context.Contains("scribe=LoadingVars")||r.Context.Contains("scribe=ResolvingCrossRefs")||r.Context.Contains("scribe=PostLoadInit")));int limit=loading?LoadingTickLimit:PerTickLimit;if(tickRows++>=limit){skipped++;return;}
    r.Seq=total++;if(head.Count<HeadCapacity)head.Add(r);else{tail[tailNext]=r;tailNext=(tailNext+1)%TailCapacity;if(tailCount<TailCapacity)tailCount++;}
   }
  }
  static bool FirstOrChanged(Pawn p,PawnCapacityDef def,string context,string value) {
   lock(gate){var key=p.thingIDNumber+"/"+def.defName+"/"+context;if(lastRead.TryGetValue(key,out var old)&&old==value)return false;
    if(lastRead.Count>=16384&&!lastRead.ContainsKey(key)){seenOverflow++;return true;}lastRead[key]=value;return true;}
  }
  static bool PainFirstOrChanged(Pawn p,string context,string value) {
   lock(gate){var key=p.thingIDNumber+"/pain/"+context;if(lastRead.TryGetValue(key,out var old)&&old==value)return false;
    if(lastRead.Count>=16384&&!lastRead.ContainsKey(key)){seenOverflow++;return true;}lastRead[key]=value;return true;}
  }
  internal static void MarkReload() {Interlocked.Increment(ref generation);lock(gate)lastRead.Clear();}
  internal static void Install() {
   mainThread=Thread.CurrentThread.ManagedThreadId;if(HandlerPawn==null||CapacityCache==null||CacheStatus==null||CacheValue==null||CachedPain==null)throw new MissingFieldException("Pawn capacity cache layout changed");
   var h=new Harmony(Owner);
   Hook(h,AccessTools.DeclaredMethod(typeof(PawnCapacitiesHandler),"GetLevel",new[]{typeof(PawnCapacityDef)}),nameof(ReadBegin),nameof(ReadEnd));
   Hook(h,AccessTools.DeclaredMethod(typeof(PawnCapacitiesHandler),"Notify_CapacityLevelsDirty"),nameof(DirtyBegin),nameof(DirtyEnd));
   Hook(h,AccessTools.DeclaredMethod(typeof(PawnCapacitiesHandler),"Clear"),nameof(DirtyBegin),nameof(ClearEnd));
   Hook(h,AccessTools.DeclaredMethod(typeof(PawnCapacityUtility),"CalculateCapacityLevel",new[]{typeof(HediffSet),typeof(PawnCapacityDef),typeof(List<PawnCapacityUtility.CapacityImpactor>),typeof(bool)}),nameof(CalcBegin),nameof(CalcEnd),nameof(CalcFinalizer));
   Hook(h,AccessTools.DeclaredMethod(typeof(PawnCapacityUtility),"CalculatePartEfficiency",new[]{typeof(HediffSet),typeof(BodyPartRecord),typeof(bool),typeof(List<PawnCapacityUtility.CapacityImpactor>)}),nameof(PartBegin),nameof(PartEnd));
   Hook(h,AccessTools.PropertyGetter(typeof(HediffSet),"PainTotal"),nameof(PainReadBegin),nameof(PainReadEnd));
   Hook(h,AccessTools.DeclaredMethod(typeof(HediffSet),"CalculatePain"),nameof(PainCalcBegin),nameof(PainCalcEnd),nameof(PainCalcFinalizer));
   Hook(h,AccessTools.DeclaredMethod(typeof(HediffSet),"DirtyCache"),nameof(PainDirtyBegin),nameof(PainDirtyEnd));
   Hook(h,AccessTools.DeclaredMethod(typeof(HediffSet),"DirtyPainCache"),nameof(PainDirtyBegin),nameof(PainDirtyEnd));
   Hook(h,AccessTools.PropertyGetter(typeof(Hediff),"PainOffset"),nameof(PainPartBegin),nameof(PainPartEnd));
   Hook(h,AccessTools.PropertyGetter(typeof(Hediff_Injury),"PainOffset"),nameof(PainPartBegin),nameof(PainPartEnd));
   Hook(h,AccessTools.PropertyGetter(typeof(Hediff),"PainFactor"),nameof(PainPartBegin),nameof(PainPartEnd));
   Hook(h,AccessTools.PropertyGetter(typeof(Pawn_GeneTracker),"PainOffset"),nameof(PainGeneBegin),nameof(PainGeneEnd));
   Hook(h,AccessTools.PropertyGetter(typeof(Pawn_GeneTracker),"PainFactor"),nameof(PainGeneBegin),nameof(PainGeneEnd));
   Hook(h,AccessTools.PropertyGetter(typeof(Trait),"CurrentData"),nameof(PainTraitBegin),nameof(PainTraitEnd));
   installed=true;Log.Message("[DesyncDiagnostics] "+Probe.Version+" bounded moving/consciousness and pain-cache timeline installed for all pawns.");
  }
  static void Hook(Harmony h,MethodInfo method,string prefix,string postfix,string finalizer=null){if(method==null)throw new MissingMethodException("capacity timeline hook "+prefix);h.Patch(method,prefix:new HarmonyMethod(typeof(CapacityTimelineProbe),prefix){priority=Priority.First},postfix:new HarmonyMethod(typeof(CapacityTimelineProbe),postfix){priority=Priority.Last},finalizer:finalizer==null?null:new HarmonyMethod(typeof(CapacityTimelineProbe),finalizer){priority=Priority.Last});}
  static void ReadBegin(PawnCapacitiesHandler __instance,PawnCapacityDef capacity,ref CallState __state){__state=default;if(!Eligible||capacity==null)return;try{var p=HandlerPawn.GetValue(__instance) as Pawn;if(p==null||(capacity!=PawnCapacityDefOf.Moving&&capacity!=PawnCapacityDefOf.Consciousness&&(movingDepth==0||p!=movingPawn)))return;__state=new CallState{Valid=true,Pawn=p,Capacity=capacity,Before=Cache(__instance,capacity),Context=Context(),Tick=Tick,Map=Map(p),Thread=Thread.CurrentThread.ManagedThreadId};}catch{Interlocked.Increment(ref errors);__state=default;}}
  static void ReadEnd(PawnCapacitiesHandler __instance,float __result,CallState __state){if(!__state.Valid)return;try{var after=Cache(__instance,__state.Capacity);string result=F(__result);if(movingDepth==0&&!FirstOrChanged(__state.Pawn,__state.Capacity,__state.Context,after+";result="+result)&&__state.Before.ToString()==after.ToString())return;Add(new Row{Tick=__state.Tick,Map=__state.Map,Pawn=__state.Pawn.thingIDNumber,Thread=__state.Thread,Event="cache.read."+__state.Capacity.defName,Context=__state.Context,Before=__state.Before.ToString(),After=after.ToString(),Detail="result="+result,Stack=Stack(__state.Tick)});}catch{Interlocked.Increment(ref errors);}}
  static void DirtyBegin(PawnCapacitiesHandler __instance,ref CallState __state){__state=default;if(!Eligible)return;try{var p=HandlerPawn.GetValue(__instance) as Pawn;if(p==null)return;__state=new CallState{Valid=true,Pawn=p,Before=Cache(__instance,PawnCapacityDefOf.Moving),Context=Context(),Tick=Tick,Map=Map(p),Thread=Thread.CurrentThread.ManagedThreadId};}catch{Interlocked.Increment(ref errors);__state=default;}}
  static void DirtyEnd(PawnCapacitiesHandler __instance,CallState __state)=>DirtyRecord(__instance,__state,"cache.dirty");
  static void ClearEnd(PawnCapacitiesHandler __instance,CallState __state)=>DirtyRecord(__instance,__state,"cache.clear");
  static void DirtyRecord(PawnCapacitiesHandler handler,CallState s,string ev){if(!s.Valid)return;try{var after=Cache(handler,PawnCapacityDefOf.Moving);Add(new Row{Tick=s.Tick,Map=s.Map,Pawn=s.Pawn.thingIDNumber,Thread=s.Thread,Event=ev,Context=s.Context,Before=s.Before.ToString(),After=after.ToString(),Detail=Health(s.Pawn),Stack=s.Before.Status=="Cached"?Stack(s.Tick):"not-captured"});}catch{Interlocked.Increment(ref errors);}}
  static void CalcBegin(HediffSet diffSet,PawnCapacityDef capacity,ref CalcState __state){__state=default;if(!Eligible||(capacity!=PawnCapacityDefOf.Moving&&capacity!=PawnCapacityDefOf.Consciousness)||diffSet?.pawn==null)return;try{var p=diffSet.pawn;__state=new CalcState{Valid=true,Root=true,Pawn=p,PreviousPawn=movingPawn,Capacity=capacity,PreviousCapacity=activeCapacity,Tick=Tick,Map=Map(p),Thread=Thread.CurrentThread.ManagedThreadId,Context=Context(),Hediffs=Health(p)};movingDepth++;movingPawn=p;activeCapacity=capacity;}catch{Interlocked.Increment(ref errors);__state=default;}}
  static void CalcEnd(float __result,CalcState __state){if(!__state.Valid)return;try{Add(new Row{Tick=__state.Tick,Map=__state.Map,Pawn=__state.Pawn.thingIDNumber,Thread=__state.Thread,Event="capacity.calculated."+__state.Capacity.defName,Context=__state.Context,Before=__state.Hediffs,After=Health(__state.Pawn),Detail="result="+F(__result),Stack=Stack(__state.Tick)});}catch{Interlocked.Increment(ref errors);}}
  static Exception CalcFinalizer(Exception __exception,CalcState __state){if(__state.Valid&&__state.Root){if(movingDepth>0)movingDepth--;movingPawn=__state.PreviousPawn;activeCapacity=__state.PreviousCapacity;}return __exception;}
  static void PartBegin(HediffSet diffSet,BodyPartRecord part,ref PartState __state){__state=default;if(!Eligible||movingDepth==0||diffSet?.pawn!=movingPawn||part==null)return;try{__state=new PartState{Valid=true,Pawn=diffSet.pawn,Capacity=activeCapacity?.defName??"unknown",Part=(part.def?.defName??"unknown")+":"+(part.customLabel??"-")+":parent="+(part.parent?.def?.defName??"root"),Tick=Tick,Map=Map(diffSet.pawn),Thread=Thread.CurrentThread.ManagedThreadId,Context=Context()};}catch{Interlocked.Increment(ref errors);__state=default;}}
  static void PartEnd(float __result,PartState __state){if(!__state.Valid)return;try{Add(new Row{Tick=__state.Tick,Map=__state.Map,Pawn=__state.Pawn.thingIDNumber,Thread=__state.Thread,Event="capacity.part."+__state.Capacity,Context=__state.Context,Detail="part="+__state.Part+";result="+F(__result)});}catch{Interlocked.Increment(ref errors);}}
  static void PainReadBegin(HediffSet __instance,ref PainState __state) {__state=default;if(!Eligible||__instance?.pawn==null)return;try{var p=__instance.pawn;__state=new PainState {Valid=true,Pawn=p,Tick=Tick,Map=Map(p),Thread=Thread.CurrentThread.ManagedThreadId,Context=Context(),Before=PainCache(__instance)};}catch{Interlocked.Increment(ref errors);__state=default;}}
  static void PainReadEnd(HediffSet __instance,float __result,PainState __state) {if(!__state.Valid)return;try{var after=PainCache(__instance);var result=F(__result);if(!PainFirstOrChanged(__state.Pawn,__state.Context,after+";result="+result)&&__state.Before==after)return;Add(new Row{Tick=__state.Tick,Map=__state.Map,Pawn=__state.Pawn.thingIDNumber,Thread=__state.Thread,Event="pain.read",Context=__state.Context,Before=__state.Before,After=after,Detail="result="+result,Stack=Stack(__state.Tick)});}catch{Interlocked.Increment(ref errors);}}
  static void PainCalcBegin(HediffSet __instance,ref PainState __state) {__state=default;if(!Eligible||__instance?.pawn==null)return;try{var p=__instance.pawn;__state=new PainState {Valid=true,Scoped=true,Pawn=p,PreviousPawn=painPawn,Tick=Tick,Map=Map(p),Thread=Thread.CurrentThread.ManagedThreadId,Context=Context(),Before=PainCache(__instance)};painDepth++;painPawn=p;}catch{Interlocked.Increment(ref errors);__state=default;}}
  static void PainCalcEnd(HediffSet __instance,float __result,PainState __state) {if(!__state.Valid)return;try{Add(new Row{Tick=__state.Tick,Map=__state.Map,Pawn=__state.Pawn.thingIDNumber,Thread=__state.Thread,Event="pain.calculated",Context=__state.Context,Before=__state.Before,After=PainCache(__instance),Detail="result="+F(__result)+";"+Health(__state.Pawn),Stack=Stack(__state.Tick,true)});}catch{Interlocked.Increment(ref errors);}}
  static Exception PainCalcFinalizer(Exception __exception,PainState __state) {if(__state.Valid&&__state.Scoped){if(painDepth>0)painDepth--;painPawn=__state.PreviousPawn;}return __exception;}
  static void PainDirtyBegin(HediffSet __instance,ref PainState __state) {__state=default;if(!Eligible||__instance?.pawn==null)return;try{var p=__instance.pawn;__state=new PainState {Valid=true,Pawn=p,Tick=Tick,Map=Map(p),Thread=Thread.CurrentThread.ManagedThreadId,Context=Context(),Before=PainCache(__instance)};}catch{Interlocked.Increment(ref errors);__state=default;}}
  static void PainDirtyEnd(HediffSet __instance,MethodBase __originalMethod,PainState __state) {if(!__state.Valid)return;try{var after=PainCache(__instance);Add(new Row{Tick=__state.Tick,Map=__state.Map,Pawn=__state.Pawn.thingIDNumber,Thread=__state.Thread,Event="pain.dirty."+__originalMethod.Name,Context=__state.Context,Before=__state.Before,After=after,Detail=Health(__state.Pawn),Stack=__state.Before!="unavailable"&&__state.Before!="-1/bf800000"?Stack(__state.Tick,true):"not-captured"});}catch{Interlocked.Increment(ref errors);}}
  static void PainPartBegin(Hediff __instance,ref PartState __state) {__state=default;if(!Eligible||painDepth==0||__instance?.pawn!=painPawn)return;try{var part=__instance.Part;__state=new PartState {Valid=true,Pawn=painPawn,Part=(__instance.def?.defName??"unknown")+"#"+__instance.loadID+"@"+(part?.def?.defName??"whole")+":"+(part?.customLabel??"-"),Tick=Tick,Map=Map(painPawn),Thread=Thread.CurrentThread.ManagedThreadId,Context=Context()};}catch{Interlocked.Increment(ref errors);__state=default;}}
  static void PainPartEnd(MethodBase __originalMethod,float __result,PartState __state) {if(!__state.Valid)return;try{Add(new Row{Tick=__state.Tick,Map=__state.Map,Pawn=__state.Pawn.thingIDNumber,Thread=__state.Thread,Event="pain.component."+__originalMethod.Name,Context=__state.Context,Detail="hediff="+__state.Part+";result="+F(__result)});}catch{Interlocked.Increment(ref errors);}}
  static void PainGeneBegin(Pawn_GeneTracker __instance,ref PartState __state) {__state=default;if(!Eligible||painDepth==0||__instance?.pawn!=painPawn)return;try{__state=new PartState {Valid=true,Pawn=painPawn,Tick=Tick,Map=Map(painPawn),Thread=Thread.CurrentThread.ManagedThreadId,Context=Context()};}catch{Interlocked.Increment(ref errors);__state=default;}}
  static void PainGeneEnd(MethodBase __originalMethod,float __result,PartState __state) {if(!__state.Valid)return;try{Add(new Row{Tick=__state.Tick,Map=__state.Map,Pawn=__state.Pawn.thingIDNumber,Thread=__state.Thread,Event="pain.gene."+__originalMethod.Name,Context=__state.Context,Detail="result="+F(__result)});}catch{Interlocked.Increment(ref errors);}}
  static void PainTraitBegin(Trait __instance,ref PartState __state) {__state=default;if(!Eligible||painDepth==0||__instance?.pawn!=painPawn)return;try{__state=new PartState {Valid=true,Pawn=painPawn,Part=(__instance.def?.defName??"unknown")+":degree="+__instance.Degree,Tick=Tick,Map=Map(painPawn),Thread=Thread.CurrentThread.ManagedThreadId,Context=Context()};}catch{Interlocked.Increment(ref errors);__state=default;}}
  static void PainTraitEnd(TraitDegreeData __result,PartState __state) {if(!__state.Valid)return;try{Add(new Row{Tick=__state.Tick,Map=__state.Map,Pawn=__state.Pawn.thingIDNumber,Thread=__state.Thread,Event="pain.trait",Context=__state.Context,Detail="trait="+__state.Part+";offset="+(__result==null?"null":F(__result.painOffset))+";factor="+(__result==null?"null":F(__result.painFactor))});}catch{Interlocked.Increment(ref errors);}}
  internal static void Checkpoint(string phase){if(!Eligible||Find.Maps==null)return;try{foreach(var map in Find.Maps){var pawns=map.mapPawns?.AllPawnsSpawned;if(pawns==null)continue;int n=Math.Min(pawns.Count,PawnLimitPerMap);for(int i=0;i<n;i++){var p=pawns[i];if(p==null)continue;Add(new Row{Tick=Tick,Map=map.uniqueID,Pawn=p.thingIDNumber,Thread=Thread.CurrentThread.ManagedThreadId,Event="checkpoint."+phase,Context=Context(),Before="moving:"+Cache(p.health?.capacities,PawnCapacityDefOf.Moving)+";consciousness:"+Cache(p.health?.capacities,PawnCapacityDefOf.Consciousness)+";pain:"+PainCache(p.health?.hediffSet),Detail=Health(p)},true);}Add(new Row{Tick=Tick,Map=map.uniqueID,Thread=Thread.CurrentThread.ManagedThreadId,Event="checkpoint.summary."+phase,Context=Context(),Detail="pawns="+pawns.Count+";recorded="+n+";limit="+PawnLimitPerMap},true);}}catch(Exception ex){Interlocked.Increment(ref errors);Log.Warning("[DesyncDiagnostics] capacity checkpoint failed: "+ex);}}
  internal static void Write(string dir,string stamp){if(!installed||writing)return;writing=true;try{lock(gate){using(var w=new StreamWriter(Path.Combine(dir,"CapacityTimeline-"+stamp+".tsv"))){Header(w,total,head.Count+tailCount);w.WriteLine("seq\ttick\tmap\tpawn\tthread\tevent\tcontext\tbefore\tafter\tdetail\tstack");foreach(var r in head)WriteRow(w,r);int start=(tailNext-tailCount+TailCapacity)%TailCapacity;for(int i=0;i<tailCount;i++)WriteRow(w,tail[(start+i)%TailCapacity]);}using(var w=new StreamWriter(Path.Combine(dir,"CapacityCheckpoints-"+stamp+".tsv"))){Header(w,checkpointTotal,checkpointCount);w.WriteLine("seq\ttick\tmap\tpawn\tthread\tevent\tcontext\tbefore\tafter\tdetail\tstack");int start=(checkpointNext-checkpointCount+CheckpointCapacity)%CheckpointCapacity;for(int i=0;i<checkpointCount;i++)WriteRow(w,checkpoints[(start+i)%CheckpointCapacity]);}}}finally{writing=false;}}
  static void Header(StreamWriter w,long captured,int retained)=>w.WriteLine("# DesyncDiagnostics "+Probe.Version+" captured="+captured+" retained="+retained+" evicted="+(captured-retained)+" errors="+errors+" skipped="+skipped+" stackSkipped="+stackSkipped+" painStackSkipped="+painStackSkipped+" seenOverflow="+seenOverflow+" perTickLimit="+PerTickLimit+" loadingTickLimit="+LoadingTickLimit);
  static void WriteRow(StreamWriter w,Row r)=>w.WriteLine(r.Seq+"\t"+r.Tick+"\t"+r.Map+"\t"+r.Pawn+"\t"+r.Thread+"\t"+Clean(r.Event)+"\t"+Clean(r.Context)+"\t"+Clean(r.Before)+"\t"+Clean(r.After)+"\t"+Clean(r.Detail)+"\t"+Clean(r.Stack));
  static string Clean(string s)=>(s??"-").Replace('\t',' ').Replace('\r',' ').Replace('\n',' ');
 }
}
