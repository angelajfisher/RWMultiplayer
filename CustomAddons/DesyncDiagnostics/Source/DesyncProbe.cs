using System;
using System.IO;
using System.Reflection;
using HarmonyLib;
using Multiplayer.API;
using RimWorld;
using Verse;

namespace DesyncDiagnostics {
 public sealed class DiagnosticsMod : Mod {
  public DiagnosticsMod(ModContentPack content) : base(content) {
   LongEventHandler.ExecuteWhenFinished(Probe.Install);
  }
 }
 public sealed class DiagnosticsGameComponent : GameComponent {
  public DiagnosticsGameComponent(Game game) { }
  public override void FinalizeInit() { Probe.Reset(); }
 }
 internal static class Probe {
  const string Owner="simone.desyncdiagnostics";
  internal const string Version="0.18.30";
  const int Capacity=262144;
  struct Row {
   internal int Map,Tick,Pawn,X,Z;
   internal ulong RandBefore,RandAfter;
   internal string Name,Event,Job,Detail;
  }
  struct ThingTickState { internal bool Valid; internal ulong Rand; internal int Map,Tick; }
  static readonly Row[] rows=new Row[Capacity];
  static int next,count; static long total,errors;
  static bool enabled,dumping;
  static readonly MethodInfo RandStateGetter=AccessTools.PropertyGetter(typeof(Rand),"StateCompressed");
  static bool Active => enabled && !dumping && MP.IsInMultiplayer && !MP.InInterface;

  internal static void Install() {
   var baseHarmony=new Harmony(Owner);
   try {
    var window=AccessTools.TypeByName("Multiplayer.Client.DesyncedWindow");
    if(window==null) throw new MissingMemberException("DesyncedWindow");
    foreach(var ctor in window.GetConstructors(BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance))
     baseHarmony.Patch(ctor,prefix:new HarmonyMethod(typeof(Probe),nameof(Dump)));
    Hook(baseHarmony,AccessTools.Method(AccessTools.TypeByName("Multiplayer.Client.AsyncTime.AsyncWorldTimeComp"),"CreateJoinPointAndSendIfHost"),nameof(JoinPointCheckpoint));
    enabled=true;
   } catch(Exception ex) {
    enabled=false; baseHarmony.UnpatchAll(Owner);
    Log.Warning("[DesyncDiagnostics] disabled: "+ex); return;
   }
   var thingHarmony=new Harmony(Owner+".thingrng");
   try {
    HookPair(thingHarmony,AccessTools.Method(typeof(Thing),"DoTick"),nameof(ThingTickBegin),nameof(ThingTickEnd));
    Log.Message("[DesyncDiagnostics] "+Version+" continuous all-map Thing.DoTick RNG attribution installed.");
   } catch(Exception ex) {
    thingHarmony.UnpatchAll(thingHarmony.Id);
    Log.Warning("[DesyncDiagnostics] Thing.DoTick attribution disabled: "+ex);
   }
   InstallTargeted("workselection", WorkSelectionProbe.Install);
   InstallTargeted("jobids", JobIdProbe.Install);
   InstallTargeted("haulselection", HaulSelectionProbe.Install);
   InstallTargeted("craftingprogress", CraftingProgressProbe.Install);
   InstallTargeted("worldpawn", WorldPawnProbe.Install);
   InstallTargeted("recreation", RecreationProbe.Install);
  }
  static void InstallTargeted(string name,Action install) {
   try { install(); } catch(Exception ex) {
    new Harmony(Owner+"."+name).UnpatchAll(Owner+"."+name);
    Log.Warning("[DesyncDiagnostics] "+name+" probe disabled: "+ex);
   }
  }
  static void WriteTargeted(string dir,string stamp) {
   try { RecreationProbe.Write(dir,stamp); } catch(Exception ex) { Log.Warning("[DesyncDiagnostics] recreation dump failed: "+ex); }
   try { WorldPawnProbe.Write(dir,stamp); } catch(Exception ex) { Log.Warning("[DesyncDiagnostics] world pawn dump failed: "+ex); }
   try { WorkSelectionProbe.Write(dir,stamp); } catch(Exception ex) { Log.Warning("[DesyncDiagnostics] work selection dump failed: "+ex); }
   try { CraftingProgressProbe.Write(dir,stamp); } catch(Exception ex) { Log.Warning("[DesyncDiagnostics] crafting progress dump failed: "+ex); }
   try { HaulSelectionProbe.Write(dir,stamp); } catch(Exception ex) { Log.Warning("[DesyncDiagnostics] haul selection dump failed: "+ex); }
   try { JobIdProbe.Write(dir,stamp); } catch(Exception ex) { Log.Warning("[DesyncDiagnostics] job ID dump failed: "+ex); }
  }
  static void Hook(Harmony harmony,MethodInfo method,string prefix) {
   if(method==null) throw new MissingMethodException(prefix);
   harmony.Patch(method,prefix:new HarmonyMethod(typeof(Probe),prefix));
  }
  static void HookPair(Harmony harmony,MethodInfo method,string prefix,string postfix) {
   if(method==null) throw new MissingMethodException(prefix);
   harmony.Patch(method,prefix:new HarmonyMethod(typeof(Probe),prefix),postfix:new HarmonyMethod(typeof(Probe),postfix));
  }
  static void Add(Row row) {
   rows[next]=row; next=(next+1)%Capacity; if(count<Capacity) count++; total++;
  }
  static ulong RandState() => (ulong)RandStateGetter.Invoke(null,null);
  static void ThingTickBegin(Thing __instance,out ThingTickState __state) {
   __state=default;
   if(!Active||__instance==null) return;
   try {
    var map=__instance.MapHeld; if(map==null) return;
    int tick=Find.TickManager?.TicksGame??0; if(tick<=0) return;
    __state=new ThingTickState { Valid=true,Rand=RandState(),Map=map.uniqueID,Tick=tick };
   } catch { errors++; }
  }
  static void ThingTickEnd(Thing __instance,ThingTickState __state) {
   if(!__state.Valid) return;
   try {
    ulong after=RandState(); if(after==__state.Rand) return;
    var pawn=__instance as Pawn; var pos=__instance.Position;
    Add(new Row { Event="thing.rng",Map=__state.Map,Tick=__state.Tick,
     Pawn=__instance.thingIDNumber,Name=pawn?.Name?.ToStringShort??__instance.def?.label??__instance.def?.defName,
     Job=pawn?.CurJob?.def?.defName,X=pos.x,Z=pos.z,
     RandBefore=__state.Rand,RandAfter=after,
     Detail=__instance.GetType().FullName+" def="+__instance.def?.defName+
      " spawned="+__instance.Spawned+" mapHeld="+(__instance.MapHeld?.uniqueID??0) });
   } catch { errors++; }
  }
  internal static void Reset() {
   if(enabled) Add(new Row {Event="game.finalize",Tick=Find.TickManager?.TicksGame??0});
  }
  internal static void JoinPointCheckpoint() {
   if(!enabled||dumping) return; dumping=true;
   try {
    Add(new Row {Event="joinpoint.begin",Tick=Find.TickManager?.TicksGame??0});
    var dir=Path.Combine(GenFilePaths.SaveDataFolderPath,"DesyncDiagnostics");
    Directory.CreateDirectory(dir);
    var stamp=DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff");
    // The host never opens a DesyncedWindow, so without these its journal is lost
    // and a desync can only be read from the joiner's side.
    SaveEvents(Path.Combine(dir,"Events-"+stamp+".tsv"));
    WriteTargeted(dir,stamp);
    Log.Message("[DesyncDiagnostics] "+Version+" host join-point checkpoint "+stamp+" at "+dir);
   } catch(Exception ex) { Log.Warning("[DesyncDiagnostics] join-point checkpoint failed: "+ex); }
   finally { dumping=false; }
  }
  internal static void Dump() {
   if(!enabled||dumping) return; dumping=true;
   try {
    var dir=Path.Combine(GenFilePaths.SaveDataFolderPath,"DesyncDiagnostics");
    Directory.CreateDirectory(dir);
    var stamp=DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff");
    SaveEvents(Path.Combine(dir,"Events-"+stamp+".tsv"));
    WriteTargeted(dir,stamp);
    Log.Message("[DesyncDiagnostics] "+Version+" full desync dump "+stamp+" at "+dir);
   } catch(Exception ex) { Log.Warning("[DesyncDiagnostics] dump failed: "+ex); }
   finally { dumping=false; }
  }
  static string Clean(string value)=>(value??"-").Replace('\t',' ').Replace('\r',' ').Replace('\n',' ');
  static void SaveEvents(string path) {
   using(var writer=new StreamWriter(path)) {
    writer.WriteLine("# DesyncDiagnostics "+Version+" captured="+total+" retained="+count+" evicted="+(total-count)+" errors="+errors);
    writer.WriteLine("seq\tmap\ttick\tevent\tpawn\tname\tjob\tx\tz\trandBefore\trandAfter\tdetail");
    int first=(next-count+Capacity)%Capacity;
    for(int i=0;i<count;i++) {
     var row=rows[(first+i)%Capacity];
     writer.WriteLine(string.Join("\t",new object[]{total-count+i,row.Map,row.Tick,row.Event,row.Pawn,Clean(row.Name),Clean(row.Job),row.X,row.Z,row.RandBefore,row.RandAfter,Clean(row.Detail)}));
    }
   }
  }
 }
}
