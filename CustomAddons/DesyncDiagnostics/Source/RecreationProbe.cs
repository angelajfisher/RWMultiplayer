using System;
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
 // Observe existing recreation selection calls and their RNG states; never rerun a choice.
 internal static class RecreationProbe {
  const int Capacity=32768,PerTickLimit=512;
  struct Row {internal long Seq;internal int Tick,Map,Pawn;internal ulong Before,After;internal string Event,Detail;}
  struct OuterState {internal Pawn Previous;internal ulong Before;internal bool Valid;}
  static readonly Row[] rows=new Row[Capacity];static readonly object gate=new object();
  static readonly MethodInfo rand=AccessTools.PropertyGetter(typeof(Rand),"StateCompressed");
  static int next,count,lastTick=int.MinValue,atTick,hooks,failed;static long total,skipped,errors;static bool installed;
  [ThreadStatic] static Pawn current;
  static bool Active=>installed&&MP.IsInMultiplayer&&!MP.InInterface;
  static ulong State()=>(ulong)rand.Invoke(null,null);
  internal static void Install(){
   var h=new Harmony("simone.desyncdiagnostics.recreation");
   try {
    var outer=AccessTools.DeclaredMethod(typeof(JobGiver_GetJoy),"TryGiveJob");if(outer==null||rand==null)throw new MissingMethodException("recreation selection");
    h.Patch(outer,prefix:new HarmonyMethod(typeof(RecreationProbe),nameof(Begin)){priority=Priority.First},postfix:new HarmonyMethod(typeof(RecreationProbe),nameof(End)){priority=Priority.Last},finalizer:new HarmonyMethod(typeof(RecreationProbe),nameof(Finish)));
    var methods=new HashSet<MethodInfo>();
    foreach(var assembly in AppDomain.CurrentDomain.GetAssemblies()){
     Type[] types;try{types=assembly.GetTypes();}catch(ReflectionTypeLoadException ex){types=ex.Types;}catch{continue;}
     foreach(var t in types){if(t==null||!typeof(JoyGiver).IsAssignableFrom(t))continue;
      foreach(var m in t.GetMethods(BindingFlags.DeclaredOnly|BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic)){
       if(m.IsAbstract||m.ContainsGenericParameters||m.GetParameters().Length!=1||m.GetParameters()[0].ParameterType!=typeof(Pawn))continue;
       string post=m.Name=="GetChance"&&m.ReturnType==typeof(float)?nameof(Chance):m.Name=="CanBeGivenTo"&&m.ReturnType==typeof(bool)?nameof(Eligible):m.Name=="TryGiveJob"&&m.ReturnType==typeof(Job)?nameof(Choice):null;
       if(post==null||!methods.Add(m))continue;
       try{h.Patch(m,prefix:new HarmonyMethod(typeof(RecreationProbe),nameof(WorkerBegin)),postfix:new HarmonyMethod(typeof(RecreationProbe),post){priority=Priority.Last});hooks++;}catch{failed++;}
      }
     }
    }
    if(hooks==0)throw new MissingMethodException("recreation worker hooks");
    installed=true;Log.Message("[DesyncDiagnostics] "+Probe.Version+" recreation journal installed; hooks="+hooks+" failed="+failed+".");
   }catch(Exception ex){h.UnpatchAll(h.Id);Log.Warning("[DesyncDiagnostics] recreation journal unavailable: "+ex);}
  }
  static void Begin(Pawn pawn,out OuterState __state){__state=new OuterState{Previous=current};if(!Active){current=null;return;}try{__state.Before=State();__state.Valid=true;current=pawn;}catch{current=null;System.Threading.Interlocked.Increment(ref errors);}}
  static void End(Pawn pawn,Job __result,OuterState __state){if(!__state.Valid)return;Safe(pawn,"selection",__state.Before,"job="+JobText(__result));}
  static Exception Finish(Exception __exception,OuterState __state){current=__state.Previous;return __exception;}
  static void WorkerBegin(out ulong __state){__state=0;if(!Active||current==null)return;try{__state=State();}catch{System.Threading.Interlocked.Increment(ref errors);}}
  static void Chance(JoyGiver __instance,Pawn __0,float __result,ulong __state){if(current!=__0||!Active)return;Safe(__0,"chance",__state,Info(__instance)+";result="+__result.ToString("R",CultureInfo.InvariantCulture));}
  static void Eligible(JoyGiver __instance,Pawn __0,bool __result,ulong __state){if(current!=__0||!Active)return;Safe(__0,"eligible",__state,Info(__instance)+";result="+__result);}
  static void Choice(JoyGiver __instance,Pawn __0,Job __result,ulong __state){if(current!=__0||!Active)return;Safe(__0,"choice",__state,Info(__instance)+";job="+JobText(__result));}
  static string Info(JoyGiver g)=>"giver="+(g?.def?.defName??"-")+";type="+(g?.GetType().FullName??"-");
  static string JobText(Job j)=>j==null?"null":j.def?.defName+"#"+j.loadID+";A="+j.targetA;
  static void Safe(Pawn p,string kind,ulong before,string detail){try{
   ulong after=State();int tick=Find.TickManager?.TicksGame??-1;int map=p?.MapHeld?.uniqueID??-1;
   lock(gate){if(tick!=lastTick){lastTick=tick;atTick=0;}if(atTick++>=PerTickLimit){skipped++;return;}rows[next]=new Row{Seq=total++,Tick=tick,Map=map,Pawn=p?.thingIDNumber??0,Before=before,After=after,Event=kind,Detail=detail};next=(next+1)%Capacity;if(count<Capacity)count++;}
  }catch{System.Threading.Interlocked.Increment(ref errors);}}
  static string Clean(string s)=>(s??"-").Replace('\t',' ').Replace('\r',' ').Replace('\n',' ');
  internal static void Write(string dir,string stamp){if(!installed)return;lock(gate)using(var w=new StreamWriter(Path.Combine(dir,"Recreation-"+stamp+".tsv"))){
   w.WriteLine("# DesyncDiagnostics "+Probe.Version+" captured="+total+" retained="+count+" evicted="+(total-count)+" skipped="+skipped+" errors="+errors+" hooks="+hooks+" failed="+failed+" perTickLimit="+PerTickLimit);
   w.WriteLine("seq\ttick\tmap\tpawn\tevent\trandBefore\trandAfter\tdetail");int first=(next-count+Capacity)%Capacity;
   for(int i=0;i<count;i++){var r=rows[(first+i)%Capacity];w.WriteLine(string.Join("\t",new object[]{r.Seq,r.Tick,r.Map,r.Pawn,Clean(r.Event),r.Before,r.After,Clean(r.Detail)}));}
  }}
 }
}
