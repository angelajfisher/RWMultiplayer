using System;
using System.IO;
using System.Text;
using HarmonyLib;
using Multiplayer.API;
using RimWorld;
using Verse;

namespace DesyncDiagnostics {
 // Record only checks that the game actually performs; never repeat a validator.
 internal static class AnimalWanderProbe {
  const int Capacity=8192, PerTickLimit=128, DetailLimit=16384;
  sealed class Selection {
   internal int Tick,Map,Pawn,Checks,Omitted; internal ulong Before;
   internal string Start; internal readonly StringBuilder Details=new StringBuilder();
   internal void Add(string text) {
    if(Details.Length+text.Length+1>DetailLimit) { Omitted++; return; }
    if(Details.Length>0) Details.Append('|'); Details.Append(text);
   }
  }
  struct Row { internal long Seq; internal int Tick,Map,Pawn,Checks,Omitted; internal ulong Before,After; internal string Start,Result,Details,Error; }
  static readonly Row[] rows=new Row[Capacity];
  static readonly object gate=new object();
  static readonly System.Reflection.MethodInfo rng=AccessTools.PropertyGetter(typeof(Rand),"StateCompressed");
  [ThreadStatic] static Selection current;
  static int next,count,lastTick=-1,atTick; static long total,errors,skipped; static bool installed;
  static ulong Rng() => (ulong)rng.Invoke(null,null);
  static string Cell(IntVec3 c) => c.x+":"+c.z;
  internal static void Install() {
   var h=new Harmony("simone.desyncdiagnostics.animalwander");
   try {
    var select=AccessTools.DeclaredMethod(typeof(RCellFinder),"RandomWanderDestFor");
    var valid=AccessTools.DeclaredMethod(typeof(RCellFinder),"CanWanderToCell");
    if(select==null||valid==null||rng==null) throw new MissingMethodException("animal wander hooks");
    h.Patch(select,prefix:new HarmonyMethod(typeof(AnimalWanderProbe),nameof(Begin)){priority=Priority.First},
     postfix:new HarmonyMethod(typeof(AnimalWanderProbe),nameof(End)){priority=Priority.Last},
     finalizer:new HarmonyMethod(typeof(AnimalWanderProbe),nameof(Finish)){priority=Priority.Last});
    h.Patch(valid,postfix:new HarmonyMethod(typeof(AnimalWanderProbe),nameof(Valid)){priority=Priority.Last});
    installed=true; Log.Message("[DesyncDiagnostics] "+Probe.Version+" animal wander journal installed.");
   } catch(Exception ex) { h.UnpatchAll(h.Id); Log.Warning("[DesyncDiagnostics] animal wander journal unavailable: "+ex); }
  }
  static void Begin(Pawn pawn,IntVec3 root,float radius,Danger maxDanger,bool canBashDoors,ref Selection __state) {
   __state=null;
   if(!installed||!MP.IsInMultiplayer||MP.InInterface||pawn==null||!pawn.RaceProps.Animal||pawn.MapHeld==null) return;
   try {
    int tick=Find.TickManager?.TicksGame??-1;
    if(tick!=lastTick) { lastTick=tick; atTick=0; }
    if(atTick++>=PerTickLimit||current!=null) { skipped++; return; }
    __state=new Selection {Tick=tick,Map=pawn.MapHeld.uniqueID,Pawn=pawn.thingIDNumber,Before=Rng(),
     Start="def="+pawn.def?.defName+";position="+Cell(pawn.Position)+";root="+Cell(root)+";radius="+radius.ToString("R",System.Globalization.CultureInfo.InvariantCulture)+";danger="+maxDanger+";bash="+canBashDoors+";job="+pawn.CurJob?.def?.defName};
    current=__state;
   } catch { System.Threading.Interlocked.Increment(ref errors); __state=null; }
  }
  static void Valid(IntVec3 c,int tryIndex,bool __result) {
   var s=current; if(s==null) return;
   try { s.Checks++; s.Add("candidate="+Cell(c)+",try="+tryIndex+",valid="+__result+",rng="+Rng()); }
   catch { System.Threading.Interlocked.Increment(ref errors); }
  }
  static void End(IntVec3 __result,Selection __state) {
   if(__state==null) return;
   try { Save(__state,Cell(__result),null); } catch { System.Threading.Interlocked.Increment(ref errors); }
  }
  static Exception Finish(Exception __exception,Selection __state) {
   if(__state==null) return __exception;
   try {
    if(__exception!=null) Save(__state,"unknown",__exception.GetType().FullName+": "+__exception.Message);
    if(ReferenceEquals(current,__state)) current=null; else System.Threading.Interlocked.Increment(ref errors);
   } catch { System.Threading.Interlocked.Increment(ref errors); }
   return __exception;
  }
  static void Save(Selection s,string result,string error) {
   var row=new Row {Tick=s.Tick,Map=s.Map,Pawn=s.Pawn,Before=s.Before,After=Rng(),Start=s.Start,Result=result,Checks=s.Checks,Omitted=s.Omitted,Details=s.Details.ToString(),Error=error};
   lock(gate) { row.Seq=total++; rows[next]=row; next=(next+1)%Capacity; if(count<Capacity) count++; }
  }
  static string Clean(string s)=>(s??"-").Replace('\t',' ').Replace('\r',' ').Replace('\n',' ');
  internal static void Write(string dir,string stamp) {
   if(!installed) return;
   lock(gate) using(var w=new StreamWriter(Path.Combine(dir,"AnimalWander-"+stamp+".tsv"))) {
    w.WriteLine("# DesyncDiagnostics "+Probe.Version+" captured="+total+" retained="+count+" evicted="+(total-count)+" skipped="+skipped+" errors="+errors+" perTickLimit="+PerTickLimit+" detailLimit="+DetailLimit);
    w.WriteLine("seq\ttick\tmap\tpawn\trandBefore\trandAfter\tstart\tresult\tchecks\tomitted\tdetails\terror");
    int first=(next-count+Capacity)%Capacity;
    for(int i=0;i<count;i++) { var r=rows[(first+i)%Capacity]; w.WriteLine(string.Join("\t",new object[]{r.Seq,r.Tick,r.Map,r.Pawn,r.Before,r.After,Clean(r.Start),Clean(r.Result),r.Checks,r.Omitted,Clean(r.Details),Clean(r.Error)})); }
   }
  }
 }
}
