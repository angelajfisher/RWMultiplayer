using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using HarmonyLib;
using Multiplayer.API;
using RimWorld;
using Verse;
using Verse.AI;

namespace DesyncDiagnostics {
 // Observes existing decisions only; never reruns work checks or allocates game IDs.
 internal static class CleaningRecoveryProbe {
  const string Owner="simone.desyncdiagnostics.cleaningrecovery";
  const int CleanerId=2856618, EelId=2481350, Capacity=32768, CheckpointLimit=512;
  struct Row { internal int Tick,Map; internal string Event,Detail; }
  struct State { internal bool Valid; internal int Tick,Map; internal string Detail; }
  struct Scope { internal bool Valid; internal int Tick,Map; internal string Detail; }
  static readonly Row[] rows=new Row[Capacity];
  static int next,count; static long total,errors; static bool installed,writing;
  [ThreadStatic] static int recoveryDepth;
  static readonly FieldInfo NextMessage=AccessTools.Field(typeof(UniqueIDsManager),"nextMessageID");
  static readonly FieldInfo NextJob=AccessTools.Field(typeof(UniqueIDsManager),"nextJobID");
  static readonly FieldInfo Historical=AccessTools.TypeByName("Multiplayer.Client.MessagesMarker") is Type marker ? AccessTools.Field(marker,"historical") : null;
  static readonly FieldInfo HealthPawn=AccessTools.Field(typeof(Pawn_HealthTracker),"pawn");
  static readonly MethodInfo RandState=AccessTools.PropertyGetter(typeof(Rand),"StateCompressed");
  static int Tick => Find.TickManager?.TicksGame??-1;
  static bool Active => installed&&!writing&&MP.IsInMultiplayer&&!MP.InInterface;
  static string Rng() => RandState==null?"missing":Convert.ToString(RandState.Invoke(null,null));
  static string IdField(FieldInfo field) => field==null||Find.UniqueIDsManager==null?"missing":Convert.ToString(field.GetValue(Find.UniqueIDsManager));
  static void Add(string ev,int tick,int map,string detail) {
   rows[next]=new Row {Tick=tick,Map=map,Event=ev,Detail=detail}; next=(next+1)%Capacity; if(count<Capacity) count++; total++;
  }
  static string ThingInfo(Thing t) {
   if(t==null) return "null";
   string s="id="+t.thingIDNumber+",def="+t.def?.defName+",pos="+t.Position.x+":"+t.Position.z+",spawned="+t.Spawned;
   if(t is Filth filth) s+=",age="+filth.TicksSinceThickened;
   return s;
  }
  static string PawnInfo(Pawn p) => p==null?"null":ThingInfo(p)+",job="+p.CurJob?.def?.defName+",faction="+(p.Faction?.loadID??-1);
  static string JobInfo(Job job) {
   if(job==null) return "null";
   var b=new StringBuilder(); b.Append(job.def?.defName).Append(",loadID=").Append(job.loadID);
   if(job.targetQueueA!=null) { b.Append(",targets="); int n=Math.Min(job.targetQueueA.Count,32); for(int i=0;i<n;i++) { if(i>0)b.Append('|'); b.Append(ThingInfo(job.targetQueueA[i].Thing)); } b.Append(",count=").Append(job.targetQueueA.Count); }
   return b.ToString();
  }
  internal static void Install() {
   var h=new Harmony(Owner); var type=AccessTools.TypeByName("DubsBadHygiene.WorkGiver_CleanFilth");
   Hook(h,type,"ShouldSkip",nameof(WorkBegin),nameof(BoolEnd));
   Hook(h,type,"HasJobOnThing",nameof(WorkBegin),nameof(BoolEnd));
   Hook(h,type,"JobOnThing",nameof(WorkBegin),nameof(JobEnd));
   Hook(h,typeof(JobGiver_Work),"TryIssueJobPackage",nameof(WorkBegin),nameof(ThinkEnd));
   Hook(h,typeof(Pawn_HealthTracker),"MakeUndowned",nameof(RecoveryBegin),nameof(RecoveryEnd),nameof(RecoveryFinalizer));
   Hook(h,typeof(UniqueIDsManager),"GetNextMessageID",nameof(IdBegin),nameof(IdEnd));
   installed=true;
   Log.Message("[DesyncDiagnostics] "+Probe.Version+" cleaning/recovery journal installed for cleaner="+CleanerId+" eel="+EelId+"; message counter="+(NextMessage!=null)+" job counter="+(NextJob!=null)+".");
  }
  static void Hook(Harmony h,Type type,string method,string prefix,string postfix,string finalizer=null) {
   var m=type==null?null:AccessTools.DeclaredMethod(type,method);
   if(m==null) { Log.Warning("[DesyncDiagnostics] cleaning/recovery hook missing: "+type?.FullName+"."+method); return; }
   try { h.Patch(m,prefix:new HarmonyMethod(typeof(CleaningRecoveryProbe),prefix){priority=Priority.First},postfix:new HarmonyMethod(typeof(CleaningRecoveryProbe),postfix){priority=Priority.Last},finalizer:finalizer==null?null:new HarmonyMethod(typeof(CleaningRecoveryProbe),finalizer){priority=Priority.Last}); Log.Message("[DesyncDiagnostics] cleaning/recovery hook installed: "+type.FullName+"."+method); }
   catch(Exception ex) { Log.Warning("[DesyncDiagnostics] cleaning/recovery hook failed: "+type.FullName+"."+method+": "+ex); }
  }
  static void WorkBegin(MethodBase __originalMethod,object[] __args,ref State __state) {
   __state=default; if(!Active) return;
   try {
    Pawn pawn=null; Thing target=null; bool forced=false;
    foreach(var arg in __args) { if(arg is Pawn p) pawn=p; else if(arg is Thing t) target=t; else if(arg is bool b) forced=b; }
    if(pawn?.thingIDNumber!=CleanerId) return;
    var list=pawn.MapHeld?.listerFilthInHomeArea?.FilthInHomeArea;
    __state=new State {Valid=true,Tick=Tick,Map=pawn.MapHeld?.uniqueID??0,Detail="method="+__originalMethod.DeclaringType.Name+"."+__originalMethod.Name+";pawn="+PawnInfo(pawn)+";target="+ThingInfo(target)+";forced="+forced+";homeFilthCount="+(list?.Count??-1)+";nextJob="+IdField(NextJob)+";rng="+Rng()};
   } catch { errors++; __state=default; }
  }
  static void BoolEnd(bool __result,State __state) { if(!__state.Valid)return; try { Add("work.bool",__state.Tick,__state.Map,__state.Detail+";result="+__result+";rngAfter="+Rng()); } catch { errors++; } }
  static void JobEnd(Job __result,State __state) { if(!__state.Valid)return; try { Add("work.job",__state.Tick,__state.Map,__state.Detail+";result="+JobInfo(__result)+";nextJobAfter="+IdField(NextJob)+";rngAfter="+Rng()); } catch { errors++; } }
  static void ThinkEnd(ThinkResult __result,State __state) { if(!__state.Valid)return; try { Add("work.think",__state.Tick,__state.Map,__state.Detail+";result="+JobInfo(__result.Job)+";nextJobAfter="+IdField(NextJob)+";rngAfter="+Rng()); } catch { errors++; } }
  static void RecoveryBegin(Pawn_HealthTracker __instance,ref Scope __state) {
   __state=default; if(!Active||__instance==null)return;
   try { var p=HealthPawn?.GetValue(__instance) as Pawn; if(p?.thingIDNumber!=EelId)return; __state=new Scope {Valid=true,Tick=Tick,Map=p.MapHeld?.uniqueID??0,Detail="pawn="+PawnInfo(p)+";nextMessage="+IdField(NextMessage)+";rng="+Rng()}; recoveryDepth++; }
   catch { errors++; __state=default; }
  }
  static void RecoveryEnd(Scope __state) { if(!__state.Valid)return; try { Add("recovery",__state.Tick,__state.Map,__state.Detail+";nextMessageAfter="+IdField(NextMessage)+";rngAfter="+Rng()); } catch { errors++; } }
  static Exception RecoveryFinalizer(Exception __exception,Scope __state) { if(__state.Valid) { if(recoveryDepth>0)recoveryDepth--; if(__exception!=null) try { Add("recovery.exception",__state.Tick,__state.Map,__exception.GetType().FullName); } catch { errors++; } } return __exception; }
  static void IdBegin(ref State __state) { __state=default; if(!Active||recoveryDepth==0)return; try { __state=new State {Valid=true,Tick=Tick,Detail="nextMessage="+IdField(NextMessage)+";historical="+(Historical?.GetValue(null)?.ToString()??"unknown")+";rng="+Rng()}; } catch { errors++; __state=default; } }
  static void IdEnd(int __result,State __state) { if(!__state.Valid)return; try { Add("recovery.messageId",__state.Tick,0,__state.Detail+";result="+__result+";nextMessageAfter="+IdField(NextMessage)); } catch { errors++; } }
  internal static void Checkpoint(string phase) {
   if(!installed||writing||Current.Game==null||Find.Maps==null)return;
   try { foreach(var map in Find.Maps) {
    var all=map.listerThings?.AllThings; if(all==null)continue; Pawn cleaner=null,eel=null;
    foreach(var t in all) { if(t.thingIDNumber==CleanerId)cleaner=t as Pawn; else if(t.thingIDNumber==EelId)eel=t as Pawn; }
    Add("checkpoint."+phase,Tick,map.uniqueID,"cleaner="+PawnInfo(cleaner)+";eel="+PawnInfo(eel)+";nextJob="+IdField(NextJob)+";nextMessage="+IdField(NextMessage));
    if(cleaner==null)continue;
    var list=map.listerFilthInHomeArea?.FilthInHomeArea; if(list==null) { Add("checkpoint.filth",Tick,map.uniqueID,"unavailable"); continue; }
    int n=Math.Min(list.Count,CheckpointLimit); Add("checkpoint.filth.summary",Tick,map.uniqueID,"count="+list.Count+";recorded="+n);
    for(int i=0;i<n;i++) Add("checkpoint.filth",Tick,map.uniqueID,"index="+i+";"+ThingInfo(list[i]));
   } } catch(Exception ex) { errors++; Log.Warning("[DesyncDiagnostics] cleaning checkpoint failed: "+ex); }
  }
  internal static void Write(string dir,string stamp) {
   if(!installed||writing)return; writing=true;
   try { using(var w=new StreamWriter(Path.Combine(dir,"CleaningRecovery-"+stamp+".tsv"))) {
    w.WriteLine("# DesyncDiagnostics "+Probe.Version+" captured="+total+" retained="+count+" evicted="+(total-count)+" errors="+errors+" cleaner="+CleanerId+" eel="+EelId);
    w.WriteLine("seq\ttick\tmap\tevent\tdetail"); int first=(next-count+Capacity)%Capacity;
    for(int i=0;i<count;i++) { var r=rows[(first+i)%Capacity]; w.WriteLine((total-count+i)+"\t"+r.Tick+"\t"+r.Map+"\t"+r.Event+"\t"+(r.Detail??"-").Replace('\t',' ').Replace('\n',' ').Replace('\r',' ')); }
   } } finally { writing=false; }
  }
 }
}
