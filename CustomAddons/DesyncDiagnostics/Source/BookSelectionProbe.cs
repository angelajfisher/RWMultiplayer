using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using HarmonyLib;
using Multiplayer.API;
using Verse;

namespace DesyncDiagnostics {
 // Observe the actual checks and their order, without calling any game checks again.
 internal static class BookSelectionProbe {
  const int Capacity=4096, DetailLimit=32768;
  sealed class Selection {
   internal int Tick, Map, Pawn, Checks, Outcomes, Omitted;
   internal ulong Before;
   internal readonly StringBuilder Details=new StringBuilder();
   internal void Add(string value) {
    if(Details.Length+value.Length+1>DetailLimit) { Omitted++; return; }
    if(Details.Length!=0) Details.Append('|');
    Details.Append(value);
   }
  }
  struct Row { internal long Seq; internal int Tick,Map,Pawn,Checks,Outcomes,Omitted; internal ulong Before,After; internal bool Result; internal string Selected,Details,Error; }
  static readonly Row[] rows=new Row[Capacity];
  static readonly object gate=new object();
  [ThreadStatic] static Stack<Selection> scopes;
  static int next,count; static long total,errors; static bool installed;
  static readonly System.Reflection.MethodInfo rng=AccessTools.PropertyGetter(typeof(Rand),"StateCompressed");
  static ulong Rng() => (ulong)rng.Invoke(null,null);
  static Selection Current => scopes!=null&&scopes.Count>0?scopes.Peek():null;
  internal static void Install() {
   var h=new Harmony("simone.desyncdiagnostics.bookselection");
   try {
    var select=AccessTools.DeclaredMethod(typeof(BookUtility),"TryGetRandomBookToRead");
    var valid=AccessTools.DeclaredMethod(typeof(BookUtility),"IsValidBook");
    var outcome=AccessTools.DeclaredMethod(typeof(Book),"ProvidesOutcome");
    if(select==null||valid==null||outcome==null||rng==null) throw new MissingMethodException("book selection hook missing");
    h.Patch(select,prefix:new HarmonyMethod(typeof(BookSelectionProbe),nameof(Begin)){priority=Priority.First},
     postfix:new HarmonyMethod(typeof(BookSelectionProbe),nameof(End)){priority=Priority.Last},
     finalizer:new HarmonyMethod(typeof(BookSelectionProbe),nameof(Finish)){priority=Priority.Last});
    h.Patch(valid,postfix:new HarmonyMethod(typeof(BookSelectionProbe),nameof(Valid)){priority=Priority.Last});
    h.Patch(outcome,postfix:new HarmonyMethod(typeof(BookSelectionProbe),nameof(Outcome)){priority=Priority.Last});
    installed=true;
    Log.Message("[DesyncDiagnostics] Book selection journal installed for all readers.");
   } catch(Exception ex) { h.UnpatchAll(h.Id); Log.Warning("[DesyncDiagnostics] Book selection journal unavailable: "+ex); }
  }
  static void Begin(Pawn pawn,ref Selection __state) {
   __state=null;
   if(!installed||!MP.IsInMultiplayer||MP.InInterface||pawn==null) return;
   try {
    __state=new Selection {Tick=Find.TickManager?.TicksGame??-1,Map=pawn.MapHeld?.uniqueID??0,Pawn=pawn.thingIDNumber,Before=Rng()};
    (scopes??=new Stack<Selection>()).Push(__state);
   } catch { System.Threading.Interlocked.Increment(ref errors); __state=null; }
  }
  static string Describe(Thing thing) {
   if(thing==null) return "null";
   var pos=thing.PositionHeld;
   return (thing.def?.defName??"?")+"#"+thing.thingIDNumber+"@"+pos.x+","+pos.z+":spawned="+thing.Spawned;
  }
  static void Valid(Thing thing,bool __result) {
   var state=Current; if(state==null) return;
   try { state.Checks++; state.Add("candidate:"+Describe(thing)+":valid="+__result); }
   catch { System.Threading.Interlocked.Increment(ref errors); }
  }
  static void Outcome(Book __instance,bool __result) {
   var state=Current; if(state==null) return;
   try { state.Outcomes++; state.Add("outcome:"+Describe(__instance)+":provides="+__result); }
   catch { System.Threading.Interlocked.Increment(ref errors); }
  }
  static void End(bool __result,ref Book book,Selection __state) {
   if(__state==null) return;
   try { Save(__state,__result,Describe(book),null); }
   catch { System.Threading.Interlocked.Increment(ref errors); }
  }
  static Exception Finish(Exception __exception,Selection __state) {
   if(__state==null) return __exception;
   try {
    if(__exception!=null) Save(__state,false,"unknown",__exception.GetType().FullName+": "+__exception.Message);
    if(scopes!=null&&scopes.Count>0&&ReferenceEquals(scopes.Peek(),__state)) scopes.Pop();
    else { scopes?.Clear(); System.Threading.Interlocked.Increment(ref errors); }
   } catch { System.Threading.Interlocked.Increment(ref errors); }
   return __exception;
  }
  static void Save(Selection s,bool result,string selected,string error) {
   var row=new Row {Tick=s.Tick,Map=s.Map,Pawn=s.Pawn,Checks=s.Checks,Outcomes=s.Outcomes,Omitted=s.Omitted,
    Before=s.Before,After=Rng(),Result=result,Selected=selected,Details=s.Details.ToString(),Error=error};
   lock(gate) { row.Seq=total++; rows[next]=row; next=(next+1)%Capacity; if(count<Capacity) count++; }
  }
  static string Clean(string s) => (s??"-").Replace('\t',' ').Replace('\r',' ').Replace('\n',' ');
  internal static void Write(string dir,string stamp) {
   if(!installed) return;
   lock(gate) using(var w=new StreamWriter(Path.Combine(dir,"BookSelection-"+stamp+".tsv"))) {
    w.WriteLine("# DesyncDiagnostics "+Probe.Version+" captured="+total+" retained="+count+" evicted="+(total-count)+" errors="+errors+" detailLimit="+DetailLimit);
    w.WriteLine("seq\ttick\tmap\tpawn\trandBefore\trandAfter\tresult\tselected\tchecks\toutcomes\tomitted\tdetails\terror");
    int first=(next-count+Capacity)%Capacity;
    for(int i=0;i<count;i++) { var r=rows[(first+i)%Capacity];
     w.WriteLine(string.Join("\t",new object[]{r.Seq,r.Tick,r.Map,r.Pawn,r.Before,r.After,r.Result,Clean(r.Selected),r.Checks,r.Outcomes,r.Omitted,Clean(r.Details),Clean(r.Error)}));
    }
   }
  }
 }
}
