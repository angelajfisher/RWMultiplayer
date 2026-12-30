using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Multiplayer.API;
using RimWorld;
using Verse;
using Verse.AI;

namespace DesyncDiagnostics {
 // Record actual shared job-ID allocations and job creations, without generating IDs.
 internal static class JobIdProbe {
  const int Capacity=131072, PerTickLimit=512, StackLimit=2048;
  struct Row { internal long Seq; internal int Tick,Map,Thing,Id; internal string Context,Event,Detail,Stack; }
  static readonly Row[] rows=new Row[Capacity]; static readonly object gate=new object();
  static Func<Thing> currentThing;
  static int next,count,lastTick=int.MinValue,atTick,hookCount; static long total,skipped,errors,truncated; static bool installed;
  internal static void Install() {
   var h=new Harmony("simone.desyncdiagnostics.jobids");
   try {
    var allocate=AccessTools.DeclaredMethod(typeof(UniqueIDsManager),"GetNextJobID");
    var context=AccessTools.TypeByName("Multiplayer.Client.ThingContext");
    var getter=context==null?null:AccessTools.PropertyGetter(context,"Current");
    var makers=AccessTools.GetDeclaredMethods(typeof(JobMaker)).Where(m=>m.Name=="MakeJob"&&m.ReturnType==typeof(Job)&&m.GetParameters().Length>0).ToArray();
    if(allocate==null||getter==null||makers.Length==0)throw new MissingMethodException("job ID hooks");
    currentThing=(Func<Thing>)Delegate.CreateDelegate(typeof(Func<Thing>),getter);
    h.Patch(allocate,postfix:new HarmonyMethod(typeof(JobIdProbe),nameof(Allocated)){priority=Priority.Last});
    foreach(var method in makers){h.Patch(method,postfix:new HarmonyMethod(typeof(JobIdProbe),nameof(Created)){priority=Priority.Last});hookCount++;}
    installed=true;Log.Message("[DesyncDiagnostics] "+Probe.Version+" bounded job ID journal installed; job-maker hooks="+hookCount+".");
   } catch(Exception ex){h.UnpatchAll(h.Id);Log.Warning("[DesyncDiagnostics] job ID journal unavailable: "+ex);}
  }
  static void Allocated(int __result) {
   if(!installed||!MP.IsInMultiplayer||__result<0)return;
   try {Record("allocate",__result,"-");}catch{System.Threading.Interlocked.Increment(ref errors);}
  }
  static void Created(Job __result) {
   if(!installed||!MP.IsInMultiplayer||__result==null||__result.loadID<0)return;
   try {Record("job",__result.loadID,"def="+__result.def?.defName+";A="+__result.targetA+";B="+__result.targetB);}
   catch{System.Threading.Interlocked.Increment(ref errors);}
  }
  static void Record(string ev,int id,string detail) {
   int tick=Find.TickManager?.TicksGame??-1;bool ui=MP.InInterface,command=MP.IsExecutingSyncCommand;
   var thing=currentThing();int map=thing?.MapHeld?.uniqueID??-1;
   lock(gate){
    if(tick!=lastTick){lastTick=tick;atTick=0;}if(atTick++>=PerTickLimit){skipped++;return;}
    string stack="-";if(ui||command){stack=new StackTrace(2,false).ToString();if(stack.Length>StackLimit){stack=stack.Substring(0,StackLimit);truncated++;}}
    rows[next]=new Row{Seq=total++,Tick=tick,Map=map,Thing=thing?.thingIDNumber??0,Id=id,Context=ui?"interface":command?"command":"simulation",Event=ev,Detail=detail,Stack=stack};
    next=(next+1)%Capacity;if(count<Capacity)count++;
   }
  }
  static string Clean(string s)=>(s??"-").Replace('\t',' ').Replace('\r',' ').Replace('\n','|');
  internal static void Write(string dir,string stamp){
   if(!installed)return;lock(gate)using(var w=new StreamWriter(Path.Combine(dir,"JobIds-"+stamp+".tsv"))){
    w.WriteLine("# DesyncDiagnostics "+Probe.Version+" captured="+total+" retained="+count+" evicted="+(total-count)+" skipped="+skipped+" errors="+errors+" truncated="+truncated+" jobMakerHooks="+hookCount+" perTickLimit="+PerTickLimit+" stackLimit="+StackLimit);
    w.WriteLine("seq\ttick\tmap\tthing\tid\tcontext\tevent\tdetail\tstack");int first=(next-count+Capacity)%Capacity;
    for(int i=0;i<count;i++){var r=rows[(first+i)%Capacity];w.WriteLine(string.Join("\t",new object[]{r.Seq,r.Tick,r.Map,r.Thing,r.Id,Clean(r.Context),Clean(r.Event),Clean(r.Detail),Clean(r.Stack)}));}
   }
  }
 }
}
