using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using HarmonyLib;
using Multiplayer.API;
using RimWorld;
using Verse;
using Verse.AI;

namespace DesyncDiagnostics {
 // Captures existing recipe tick and stat results; never evaluates game logic again.
 internal static class CraftingProgressProbe {
  const int Capacity=16384, PerTickLimit=128, DetailLimit=4096;
  sealed class Scope {
   internal int Tick,Map,Pawn,Delta,Omitted; internal ulong Before;
   internal JobDriver_DoBill Driver; internal UnfinishedThing Unfinished;
   internal string Start; internal readonly StringBuilder Details=new StringBuilder();
   internal void Add(string value) { if(Details.Length+value.Length+1>DetailLimit){Omitted++;return;} if(Details.Length>0)Details.Append('|');Details.Append(value); }
  }
  struct Row { internal long Seq; internal int Tick,Map,Pawn,Delta,Omitted; internal ulong Before,After; internal string Start,End,Details,Error; }
  static readonly Row[] rows=new Row[Capacity]; static readonly object gate=new object();
  static readonly MethodInfo rng=AccessTools.PropertyGetter(typeof(Rand),"StateCompressed");
  static readonly FieldInfo statField=AccessTools.Field(typeof(StatWorker),"stat");
  static readonly FieldInfo workField=AccessTools.Field(typeof(JobDriver_DoBill),"workLeft");
  static FieldInfo toilField; [ThreadStatic] static Scope current;
  static int next,count,lastTick=int.MinValue,atTick; static long total,skipped,errors; static bool installed;
  static ulong Rng() => (ulong)rng.Invoke(null,null);
  static string F(float value)=>value.ToString("R",CultureInfo.InvariantCulture);
  static string Work(JobDriver_DoBill driver,UnfinishedThing unfinished) => "driver="+F((float)workField.GetValue(driver))+";unfinished="+(unfinished==null?"null":F(unfinished.workLeft));
  internal static void Install() {
   var h=new Harmony("simone.desyncdiagnostics.craftingprogress");
   try {
    var candidates=typeof(Toils_Recipe).GetNestedTypes(BindingFlags.NonPublic|BindingFlags.Public)
     .SelectMany(t=>AccessTools.GetDeclaredMethods(t)).Where(m=>m.Name.StartsWith("<DoRecipeWork>b__",StringComparison.Ordinal)&&m.ReturnType==typeof(void)&&m.GetParameters().Length==1&&m.GetParameters()[0].ParameterType==typeof(int)).ToArray();
    if(candidates.Length!=1)throw new MissingMethodException("expected one recipe interval callback, found "+candidates.Length);
    var callback=candidates[0];toilField=AccessTools.Field(callback.DeclaringType,"toil");
    var stat=AccessTools.DeclaredMethod(typeof(StatWorker),"GetValue",new[]{typeof(Thing),typeof(bool),typeof(int)});
    if(toilField==null||stat==null||statField==null||workField==null||rng==null)throw new MissingMethodException("crafting progress hooks");
    h.Patch(callback,prefix:new HarmonyMethod(typeof(CraftingProgressProbe),nameof(Begin)){priority=Priority.First},postfix:new HarmonyMethod(typeof(CraftingProgressProbe),nameof(End)){priority=Priority.Last},finalizer:new HarmonyMethod(typeof(CraftingProgressProbe),nameof(Finish)){priority=Priority.Last});
    h.Patch(stat,postfix:new HarmonyMethod(typeof(CraftingProgressProbe),nameof(StatEnd)){priority=Priority.Last});
    installed=true;Log.Message("[DesyncDiagnostics] "+Probe.Version+" crafting progress journal installed.");
   } catch(Exception ex) {h.UnpatchAll(h.Id);Log.Warning("[DesyncDiagnostics] crafting progress journal unavailable: "+ex);}
  }
  static void Begin(object __instance,int __0,ref Scope __state) {
   __state=null;if(!installed||!MP.IsInMultiplayer||MP.InInterface)return;
   try {
    var toil=(Toil)toilField.GetValue(__instance);var pawn=toil?.actor;var driver=pawn?.jobs?.curDriver as JobDriver_DoBill;
    if(pawn?.MapHeld==null||driver==null)return;int tick=Find.TickManager?.TicksGame??-1;
    if(tick!=lastTick){lastTick=tick;atTick=0;}if(atTick++>=PerTickLimit||current!=null){skipped++;return;}
    var job=driver.job;var u=job?.targetB.Thing as UnfinishedThing;
    __state=new Scope {Tick=tick,Map=pawn.MapHeld.uniqueID,Pawn=pawn.thingIDNumber,Delta=__0,Before=Rng(),Driver=driver,Unfinished=u,
     Start="job="+job?.def?.defName+"#"+(job?.loadID??0)+";targetA="+job?.targetA+";targetB="+job?.targetB+";recipe="+job?.RecipeDef?.defName+";fastCrafting="+DebugSettings.fastCrafting+";"+Work(driver,u)};
    current=__state;
   }catch{System.Threading.Interlocked.Increment(ref errors);__state=null;}
  }
  static void StatEnd(StatWorker __instance,Thing thing,float __result) {
   var s=current;if(s==null)return;
   try { var stat=(StatDef)statField.GetValue(__instance);s.Add("stat="+stat?.defName+",thing="+(thing?.thingIDNumber??0)+",value="+F(__result)); }
   catch {System.Threading.Interlocked.Increment(ref errors);}
  }
  static void End(Scope __state) {
   if(__state==null)return;try{Save(__state,null);}catch{System.Threading.Interlocked.Increment(ref errors);}
  }
  static Exception Finish(Exception __exception,Scope __state) {
   if(__state==null)return __exception;
   try {if(__exception!=null)Save(__state,__exception.GetType().FullName);if(ReferenceEquals(current,__state))current=null;else System.Threading.Interlocked.Increment(ref errors);}
   catch{System.Threading.Interlocked.Increment(ref errors);}return __exception;
  }
  static void Save(Scope s,string error) {
   var r=new Row{Tick=s.Tick,Map=s.Map,Pawn=s.Pawn,Delta=s.Delta,Omitted=s.Omitted,Before=s.Before,After=Rng(),Start=s.Start,End=Work(s.Driver,s.Unfinished),Details=s.Details.ToString(),Error=error};
   lock(gate){r.Seq=total++;rows[next]=r;next=(next+1)%Capacity;if(count<Capacity)count++;}
  }
  static string Clean(string s)=>(s??"-").Replace('\t',' ').Replace('\r',' ').Replace('\n',' ');
  internal static void Write(string dir,string stamp) {
   if(!installed)return;lock(gate)using(var w=new StreamWriter(Path.Combine(dir,"CraftingProgress-"+stamp+".tsv"))){
    w.WriteLine("# DesyncDiagnostics "+Probe.Version+" captured="+total+" retained="+count+" evicted="+(total-count)+" skipped="+skipped+" errors="+errors+" perTickLimit="+PerTickLimit+" detailLimit="+DetailLimit);
    w.WriteLine("seq\ttick\tmap\tpawn\tdelta\trandBefore\trandAfter\tstart\tend\tomitted\tdetails\terror");int first=(next-count+Capacity)%Capacity;
    for(int i=0;i<count;i++){var r=rows[(first+i)%Capacity];w.WriteLine(string.Join("\t",new object[]{r.Seq,r.Tick,r.Map,r.Pawn,r.Delta,r.Before,r.After,Clean(r.Start),Clean(r.End),r.Omitted,Clean(r.Details),Clean(r.Error)}));}
   }
  }
 }
}
