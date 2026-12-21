using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using HarmonyLib;
using Multiplayer.API;
using RimWorld;
using Verse;
using Verse.AI;

namespace DesyncDiagnostics {
 // Local-only observation of existing path follower calls. No movement checks are rerun.
 internal static class PathProgressProbe {
  const string Owner="simone.desyncdiagnostics.pathprogress";
  const int Capacity=131072, CheckpointCapacity=8192, PerTickLimit=256, PawnLimitPerMap=1024;
  struct PathState {
   internal bool Moving,Stale,HasPath,HasRequest;
   internal IntVec3 Position,Next,Destination;
   internal float Left,Total;
   internal int Nodes,LastMoved,LastEntered;
   internal string Job,Path;
  }
  struct State {
   internal bool Valid,PreviousActive;
   internal Pawn Pawn,PreviousPawn;
   internal int Tick,Map,PreviousPaidCount,PreviousCostCount;
   internal float PreviousPaid,PreviousCost;
   internal PathState Before;
  }
  struct Row { internal long Seq; internal int Tick,Map,Pawn; internal string Event,Before,After,Detail; }
  static readonly Row[] rows=new Row[Capacity], checkpoints=new Row[CheckpointCapacity];
  static int next,count,checkpointNext,checkpointCount,mainThread,budgetTick=int.MinValue,tickRows,pendingCheckpoint;
  static long total,checkpointTotal,errors,skipped; static bool installed,writing;
  [ThreadStatic] static bool inPather;
  [ThreadStatic] static Pawn currentPawn;
  [ThreadStatic] static float paid,cost;
  [ThreadStatic] static int paidCount,costCount;
  static readonly FieldInfo PawnField=AccessTools.Field(typeof(Pawn_PathFollower),"pawn");
  static readonly FieldInfo LastEntered=AccessTools.Field(typeof(Pawn_PathFollower),"lastEnteredCellTick");
  static readonly MethodInfo RandState=AccessTools.PropertyGetter(typeof(Rand),"StateCompressed");
  static bool Active => installed&&!writing&&Thread.CurrentThread.ManagedThreadId==mainThread&&MP.IsInMultiplayer&&!MP.InInterface;
  internal static bool Capturing => inPather && Active;
  static int Tick => Find.TickManager?.TicksGame??-1;
  static string Float(float v) => v.ToString("R",CultureInfo.InvariantCulture)+"/"+BitConverter.SingleToInt32Bits(v).ToString("x8");
  static string Cell(IntVec3 v) => v.IsValid?v.x+":"+v.z:"invalid";
  static string Rng() => RandState==null?"missing":Convert.ToString(RandState.Invoke(null,null));
  static string PathNodes(PawnPath path) {
   if(path==null) return "none";
   var list=path.NodesReversed; if(list==null) return "missing";
   int n=Math.Min(path.NodesLeftCount,8); var b=new StringBuilder();
   for(int i=0;i<n;i++) { int index=path.NodesLeftCount-1-i; if(index<0||index>=list.Count)break; if(i>0)b.Append('|'); b.Append(Cell(list[index])); }
   return b.ToString();
  }
  static PathState Read(Pawn_PathFollower p,Pawn pawn,bool nodes) {
   var path=p.curPath;
   return new PathState {Moving=p.Moving,Stale=p.curPathJobIsStale,HasPath=path!=null,HasRequest=p.curPathRequest!=null,
    Position=pawn.Position,Next=p.nextCell,Destination=p.Destination.IsValid?p.Destination.Cell:IntVec3.Invalid,
    Left=p.nextCellCostLeft,Total=p.nextCellCostTotal,Nodes=path?.NodesLeftCount??-1,LastMoved=p.LastMovedTick,
    LastEntered=LastEntered==null?-1:(int)LastEntered.GetValue(p),Job=pawn.CurJob?.def?.defName,Path=nodes?PathNodes(path):null};
  }
  static string Describe(PathState s) => "pos="+Cell(s.Position)+";next="+Cell(s.Next)+";dest="+Cell(s.Destination)+
   ";left="+Float(s.Left)+";total="+Float(s.Total)+";moving="+s.Moving+";path="+s.HasPath+";request="+s.HasRequest+
   ";stale="+s.Stale+";nodes="+s.Nodes+";lastMoved="+s.LastMoved+";lastEntered="+s.LastEntered+";job="+(s.Job??"-")+";pathNodes="+(s.Path??"-");
  static void Add(Row r,bool checkpoint=false) {
   if(checkpoint) { r.Seq=checkpointTotal++; checkpoints[checkpointNext]=r; checkpointNext=(checkpointNext+1)%CheckpointCapacity; if(checkpointCount<CheckpointCapacity)checkpointCount++; return; }
   if(r.Tick!=budgetTick) { budgetTick=r.Tick; tickRows=0; }
   if(tickRows++>=PerTickLimit) { skipped++; return; }
   r.Seq=total++; rows[next]=r; next=(next+1)%Capacity; if(count<Capacity)count++;
  }
  internal static void Install() {
   mainThread=Thread.CurrentThread.ManagedThreadId;
   if(PawnField==null) throw new MissingFieldException("Pawn_PathFollower.pawn");
   var h=new Harmony(Owner);
   Patch(h,AccessTools.DeclaredMethod(typeof(Pawn_PathFollower),"PatherTick"),nameof(Begin),nameof(End),nameof(Finalizer));
   Patch(h,AccessTools.DeclaredMethod(typeof(TickList),"Tick"),nameof(FirstTickCheckpoint),null);
   Patch(h,AccessTools.DeclaredMethod(typeof(Pawn_PathFollower),"CostToPayThisTick"),null,nameof(Paid));
   Patch(h,AccessTools.DeclaredMethod(typeof(Pawn_PathFollower),"CostToMoveIntoCell",new[]{typeof(Pawn),typeof(IntVec3)}),null,nameof(CellCost));
   installed=true;
   Log.Message("[DesyncDiagnostics] "+Probe.Version+" bounded path-progress capture installed for all moving pawns.");
  }
  static void Patch(Harmony h,MethodInfo target,string prefix,string postfix,string finalizer=null) {
   if(target==null) throw new MissingMethodException("Path-progress hook "+(prefix??postfix));
   h.Patch(target,prefix:prefix==null?null:new HarmonyMethod(typeof(PathProgressProbe),prefix){priority=Priority.First},
    postfix:postfix==null?null:new HarmonyMethod(typeof(PathProgressProbe),postfix){priority=Priority.Last},
    finalizer:finalizer==null?null:new HarmonyMethod(typeof(PathProgressProbe),finalizer){priority=Priority.Last});
  }
  static void Begin(Pawn_PathFollower __instance,ref State __state) {
   __state=default; if(!Active)return;
   try {
    var pawn=PawnField.GetValue(__instance) as Pawn; if(pawn==null||!pawn.Spawned||!__instance.Moving)return;
    __state=new State {Valid=true,Pawn=pawn,Tick=Tick,Map=pawn.MapHeld?.uniqueID??0,Before=Read(__instance,pawn,false),
     PreviousActive=inPather,PreviousPawn=currentPawn,PreviousPaid=paid,PreviousCost=cost,PreviousPaidCount=paidCount,PreviousCostCount=costCount};
    inPather=true; currentPawn=pawn; paid=cost=0; paidCount=costCount=0;
   } catch { errors++; __state=default; }
  }
  static void Paid(float __result) { if(inPather) { paid=__result; paidCount++; } }
  static void CellCost(Pawn pawn,float __result) { if(inPather&&pawn==currentPawn) { cost=__result; costCount++; } }
  static void End(Pawn_PathFollower __instance,State __state) {
   if(!__state.Valid)return;
   try {
    var after=Read(__instance,__state.Pawn,false); var before=__state.Before;
    bool entered=before.Position!=after.Position;
    bool changed=entered||before.Next!=after.Next||before.HasPath!=after.HasPath||before.HasRequest!=after.HasRequest||before.Moving!=after.Moving||before.Stale!=after.Stale;
    bool near=before.Left<=3f||after.Left<=3f;
    bool sample=((__state.Tick+__state.Pawn.thingIDNumber)&7)==0;
    if(changed||near||sample||costCount>0) { after.Path=PathNodes(__instance.curPath); Add(new Row {Tick=__state.Tick,Map=__state.Map,Pawn=__state.Pawn.thingIDNumber,
     Event=entered?"cell.enter":"path.tick",Before=Describe(before),After=Describe(after),
     Detail="paid="+(paidCount==0?"none":Float(paid))+";paidCalls="+paidCount+";cellCost="+(costCount==0?"none":Float(cost))+";cellCostCalls="+costCount+";rng="+Rng()}); }
   } catch { errors++; }
  }
  static Exception Finalizer(Exception __exception,State __state) {
   if(__state.Valid) { inPather=__state.PreviousActive; currentPawn=__state.PreviousPawn; paid=__state.PreviousPaid; cost=__state.PreviousCost; paidCount=__state.PreviousPaidCount; costCount=__state.PreviousCostCount; }
   return __exception;
  }
  internal static void MarkReloadCheckpoint() => Interlocked.Exchange(ref pendingCheckpoint,1);
  static void FirstTickCheckpoint() {
   try {
    if(Volatile.Read(ref pendingCheckpoint)==0||!Active||Current.Game==null||Find.Maps==null||Find.Maps.Count==0)return;
    if(Interlocked.Exchange(ref pendingCheckpoint,0)!=0) { Checkpoint("firstSimulationTick"); CapacityTimelineProbe.Checkpoint("firstSimulationTick"); }
   } catch { errors++; }
  }
  internal static void Checkpoint(string phase) {
   if(!installed||writing||Current.Game==null||Find.Maps==null||Thread.CurrentThread.ManagedThreadId!=mainThread)return;
   try { foreach(var map in Find.Maps) {
    var pawns=map.mapPawns?.AllPawnsSpawned; if(pawns==null)continue;
    int matching=0,recorded=0;
    for(int i=0;i<pawns.Count;i++) { var pawn=pawns[i]; if(pawn?.pather==null||!pawn.pather.Moving)continue; matching++;
     if(recorded>=PawnLimitPerMap)continue;
     var state=Read(pawn.pather,pawn,true); Add(new Row {Tick=Tick,Map=map.uniqueID,Pawn=pawn.thingIDNumber,Event="checkpoint."+phase,Before=Describe(state)},true); recorded++;
    }
    Add(new Row {Tick=Tick,Map=map.uniqueID,Event="checkpoint.summary."+phase,Detail="moving="+matching+";recorded="+recorded+";limit="+PawnLimitPerMap},true);
   } } catch(Exception ex) { errors++; Log.Warning("[DesyncDiagnostics] path checkpoint failed: "+ex); }
  }
  internal static void Write(string dir,string stamp) {
   if(!installed||writing)return; writing=true;
   try { WriteRows(Path.Combine(dir,"PathProgress-"+stamp+".tsv"),rows,next,count,total); WriteRows(Path.Combine(dir,"PathCheckpoints-"+stamp+".tsv"),checkpoints,checkpointNext,checkpointCount,checkpointTotal); }
   finally { writing=false; }
  }
  static void WriteRows(string file,Row[] data,int nextIndex,int retained,long captured) {
   using(var w=new StreamWriter(file)) {
    w.WriteLine("# DesyncDiagnostics "+Probe.Version+" captured="+captured+" retained="+retained+" evicted="+(captured-retained)+" errors="+errors+" skipped="+skipped+" perTickLimit="+PerTickLimit);
    w.WriteLine("seq\ttick\tmap\tpawn\tevent\tbefore\tafter\tdetail"); int first=(nextIndex-retained+data.Length)%data.Length;
    for(int i=0;i<retained;i++) { var r=data[(first+i)%data.Length]; w.WriteLine(r.Seq+"\t"+r.Tick+"\t"+r.Map+"\t"+r.Pawn+"\t"+r.Event+"\t"+Clean(r.Before)+"\t"+Clean(r.After)+"\t"+Clean(r.Detail)); }
   }
  }
  static string Clean(string s) => (s??"-").Replace('\t',' ').Replace('\r',' ').Replace('\n',' ');
 }
}
