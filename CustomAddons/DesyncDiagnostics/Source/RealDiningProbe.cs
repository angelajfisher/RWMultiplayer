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
 // Optional, read-only instrumentation. RealDining is never a build dependency.
 internal static class RealDiningProbe {
  const string Owner="simone.desyncdiagnostics.realdining";
  const int Capacity=16384;
  struct Row {
   internal int Map,Tick,Pawn,Food,Target,CacheBefore,CacheAfter;
   internal ulong RandBefore,RandAfter;
   internal bool Interface,HadKey,HasKey;
   internal float CachedValue,Score;
   internal string Event,Def,Job,Source;
  }
  internal struct State {
   internal bool Active,HadKey,Interface;
   internal int Map,Tick,Pawn,Food,CacheBefore;
   internal ulong RandBefore;
   internal string Def;
  }
  static readonly Row[] rows=new Row[Capacity];
  static readonly MethodInfo randGetter=AccessTools.PropertyGetter(typeof(Rand),"StateCompressed");
  static FieldInfo cacheField;
  static int next,count,errors;
  static long total;
  static bool installed;

  static IDictionary<string,float> Cache => cacheField?.GetValue(null) as IDictionary<string,float>;
  static ulong RandState() => randGetter==null?0:(ulong)randGetter.Invoke(null,null);
  static int Tick => Find.TickManager?.TicksGame??-1;
  static void Add(Row row) { rows[next]=row; next=(next+1)%Capacity; if(count<Capacity) count++; total++; }
  static string Clean(string value)=>(value??"-").Replace('\t',' ').Replace('\r',' ').Replace('\n',' ');

  internal static void Install() {
   var harmony=new Harmony(Owner);
   try {
    var modData=AccessTools.TypeByName("YC.RealDining.Resource.ModData");
    if(modData==null) { Log.Message("[DesyncDiagnostics] RealDining absent; food cache probe inactive."); return; }
    cacheField=AccessTools.Field(modData,"foodClassRandomVal");
    if(cacheField==null||!typeof(IDictionary<string,float>).IsAssignableFrom(cacheField.FieldType)||randGetter==null)
     throw new MissingMemberException("RealDining cache or Rand.StateCompressed");
    var score=AccessTools.Method(typeof(FoodUtility),"FoodOptimality",new[]{typeof(Pawn),typeof(Thing),typeof(ThingDef),typeof(float),typeof(bool)});
    if(score==null) throw new MissingMethodException("FoodUtility.FoodOptimality");
    harmony.Patch(score,
     prefix:new HarmonyMethod(typeof(RealDiningProbe),nameof(ScoreBegin)){priority=Priority.First},
     postfix:new HarmonyMethod(typeof(RealDiningProbe),nameof(ScoreEnd)){priority=Priority.Last});
    foreach(var name in new[]{"JobGiver_DropUnusedInventory","JobGiver_PackFood","JobGiver_GetFood"}) {
     var type=AccessTools.TypeByName("RimWorld."+name)??AccessTools.TypeByName("Verse.AI."+name);
     var method=type==null?null:AccessTools.Method(type,"TryGiveJob",new[]{typeof(Pawn)});
     if(method==null) { Log.Warning("[DesyncDiagnostics] RealDining food job hook missing: "+name); continue; }
     harmony.Patch(method,
      prefix:new HarmonyMethod(typeof(RealDiningProbe),nameof(JobBegin)),
      postfix:new HarmonyMethod(typeof(RealDiningProbe),nameof(JobEnd)));
    }
    installed=true;
    Log.Message("[DesyncDiagnostics] "+Probe.Version+" RealDining cache/RNG and food job probes installed.");
   } catch(Exception ex) {
    harmony.UnpatchAll(Owner); cacheField=null; installed=false;
    Log.Warning("[DesyncDiagnostics] RealDining probe disabled: "+ex);
   }
  }

  static void ScoreBegin(Pawn __0,Thing __1,ThingDef __2,ref State __state) {
   try {
    if(!installed||!MP.IsInMultiplayer||__0?.RaceProps?.Humanlike!=true||__2==null) return;
    var cache=Cache;
    if(cache==null) return;
    __state=new State {Active=true,HadKey=cache.ContainsKey(__2.defName),
     CacheBefore=cache.Count,Def=__2.defName,Interface=MP.InInterface,
     Map=__0.Map?.uniqueID??0,Tick=Tick,Pawn=__0.thingIDNumber,
     Food=__1?.thingIDNumber??0,RandBefore=RandState()};
   } catch { errors++; }
  }
  static void ScoreEnd(ref State __state,float __result) {
   if(!__state.Active||__state.HadKey) return;
   try {
    var cache=Cache;
    if(cache==null) return;
    bool has=cache.TryGetValue(__state.Def,out var value);
    ulong after=RandState();
    if(!has&&after==__state.RandBefore) return;
    Add(new Row {Event="score.miss",Source="FoodUtility.FoodOptimality",Map=__state.Map,Tick=__state.Tick,
     Pawn=__state.Pawn,Food=__state.Food,Def=__state.Def,Interface=__state.Interface,
     HadKey=false,HasKey=has,CachedValue=value,Score=__result,
     CacheBefore=__state.CacheBefore,CacheAfter=cache.Count,
     RandBefore=__state.RandBefore,RandAfter=after});
   } catch { errors++; }
  }
  static void JobBegin(Pawn __0,ref State __state) {
   try {
    if(!installed||!MP.IsInMultiplayer||MP.InInterface||__0?.RaceProps?.Humanlike!=true) return;
    var cache=Cache;
    if(cache==null) return;
    __state=new State {Active=true,Map=__0.Map?.uniqueID??0,Tick=Tick,
     Pawn=__0.thingIDNumber,CacheBefore=cache.Count,RandBefore=RandState()};
   } catch { errors++; }
  }
  static void JobEnd(object __instance,ref State __state,Job __result) {
   if(!__state.Active) return;
   try {
    var cache=Cache;
    if(cache==null) return;
    ulong after=RandState();
    if(__result==null&&after==__state.RandBefore&&cache.Count==__state.CacheBefore) return;
    Add(new Row {Event="food.job",Source=__instance?.GetType().Name,
     Map=__state.Map,Tick=__state.Tick,Pawn=__state.Pawn,
     Job=__result?.def?.defName,Target=__result?.targetA.Thing?.thingIDNumber??0,
     CacheBefore=__state.CacheBefore,CacheAfter=cache.Count,
     RandBefore=__state.RandBefore,RandAfter=after});
   } catch { errors++; }
  }
  internal static void Reset() {
   // A join-point reload calls FinalizeInit. Keep the events from before it.
   if(!installed) return;
   try {
    var cache=Cache;
    Add(new Row {Event="game.finalize",Tick=Tick,CacheBefore=cache?.Count??-1,
     CacheAfter=cache?.Count??-1,RandBefore=RandState(),RandAfter=RandState()});
   } catch { errors++; }
  }
  internal static void Dump(string dir,string stamp) {
   if(!installed) return;
   try {
    using(var writer=new StreamWriter(Path.Combine(dir,"RealDiningEvents-"+stamp+".tsv"))) {
     writer.WriteLine("# DesyncDiagnostics "+Probe.Version+" captured="+total+" retained="+count+" evicted="+(total-count)+" errors="+errors);
     writer.WriteLine("seq\tmap\ttick\tevent\tsource\tpawn\tfood\tdef\tinterface\thadKey\thasKey\tcacheBefore\tcacheAfter\tcachedValue\tscore\trandBefore\trandAfter\tjob\ttarget");
     int first=(next-count+Capacity)%Capacity;
     for(int i=0;i<count;i++) {
      var row=rows[(first+i)%Capacity];
      writer.WriteLine(string.Join("\t",new object[]{total-count+i,row.Map,row.Tick,row.Event,Clean(row.Source),row.Pawn,row.Food,Clean(row.Def),row.Interface,row.HadKey,row.HasKey,row.CacheBefore,row.CacheAfter,row.CachedValue.ToString("R",CultureInfo.InvariantCulture),row.Score.ToString("R",CultureInfo.InvariantCulture),row.RandBefore,row.RandAfter,Clean(row.Job),row.Target}));
     }
    }
    using(var writer=new StreamWriter(Path.Combine(dir,"RealDiningCache-"+stamp+".tsv"))) {
     writer.WriteLine("# DesyncDiagnostics "+Probe.Version+" RealDining foodClassRandomVal; tick="+Tick);
     writer.WriteLine("def\tvalue");
     var cache=Cache;
     if(cache!=null) foreach(var entry in cache.OrderBy(x=>x.Key,StringComparer.Ordinal))
      writer.WriteLine(Clean(entry.Key)+"\t"+entry.Value.ToString("R",CultureInfo.InvariantCulture));
    }
   } catch(Exception ex) { Log.Warning("[DesyncDiagnostics] RealDining dump failed: "+ex); }
  }
 }
}
