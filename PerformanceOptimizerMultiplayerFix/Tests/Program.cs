using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using HarmonyLib;
using Multiplayer.Client;
using Multiplayer.Client.Comp;
using Multiplayer.Common;
using Multiplayer.Common.Networking.Packet;
using PerformanceOptimizerMultiplayerFix;
using RimWorld;
using Verse;
using MP = Multiplayer.Client.Multiplayer;

static class Program
{
 static T Empty<T>() => (T)FormatterServices.GetUninitializedObject(typeof(T));
 static int calls,checks;
 static void Check(bool ok,string label){if(!ok)throw new Exception(label);checks++;Console.WriteLine("PASS: "+label);}
 static void TestType(Type po,Type roleType,Harmony h,bool guarded)
 {
  AccessTools.Field(po,"refreshRateStatic").SetValue(null,30);
  var target=AccessTools.Method(roleType,"RecacheActivity"); var original=AccessTools.Method(po,"Prefix");
  if (!guarded || roleType==typeof(Precept_RoleMulti))
  { h.Patch(target,prefix:new HarmonyMethod(original){priority=int.MaxValue});h.Patch(target,prefix:new HarmonyMethod(typeof(Program),nameof(Body)){priority=Priority.Last}); }
  var role=FormatterServices.GetUninitializedObject(roleType); int before=calls;
  target.Invoke(role,null);target.Invoke(role,null);
  Check(calls-before==(guarded?2:1),(guarded?"guard allows each faction refresh: ":"real optimizer shares one throttle entry: ")+roleType.Name);
  if (!guarded)return;
  MP.game.gameComp.multifaction=false;before=calls;target.Invoke(role,null);target.Invoke(role,null);
  Check(calls-before<=1,"single-faction optimizer throttle retained: "+roleType.Name);
  MP.game.gameComp.multifaction=true;before=calls;target.Invoke(role,null);Check(calls-before==1,"guard resumes for multifaction: "+roleType.Name);
 }
 static bool Body(){calls++;return false;}
 static bool LogMessage(string text){Console.WriteLine(text);return false;}
 static bool IsMultiplayer(){return true;}
 static void TestPlantReloadRisk(TickManager ticks)
 {
  var optimization=AccessTools.TypeByName("PerformanceOptimizer.Optimization_Plant_TickLong");
  var prefix=AccessTools.DeclaredMethod(optimization,"Prefix");
  var plant=Empty<Plant>(); plant.def=Empty<ThingDef>(); plant.thingIDNumber=90901;
  var definitions=AccessTools.Field(optimization,"throttledPlants").GetValue(null);
  definitions.GetType().GetMethod("Add").Invoke(definitions,new object[]{plant.def});
  var cache=(System.Collections.IDictionary)AccessTools.Field(optimization,"cachedResults").GetValue(null);
  cache.Clear(); AccessTools.Field(optimization,"refreshRateStatic").SetValue(null,6000);
  var tickField=AccessTools.Field(typeof(TickManager),"ticksGameInt");
  tickField.SetValue(ticks,0);
  Check((bool)prefix.Invoke(null,new object[]{plant}),"plant throttle records the existing peer's earlier tick");
  tickField.SetValue(ticks,2000);
  Check(!(bool)prefix.Invoke(null,new object[]{plant}),"existing peer skips a plant long tick while its throttle is warm");
  cache.Clear();
  Check((bool)prefix.Invoke(null,new object[]{plant}),"a peer with the same game state but a cold cache runs that same plant long tick");
  Check((int)AccessTools.DeclaredMethod(optimization,"ThrottleRateInt").Invoke(null,new object[]{plant})==6000,"the cold-cache tick also uses the optimizer's longer time increment");
  cache.Clear(); definitions.GetType().GetMethod("Clear").Invoke(definitions,null); tickField.SetValue(ticks,0);
 }
 static void Main(string[] args)
 {
  Assembly.LoadFrom(args[0]);
  var h=new Harmony("po.role.fixture");
  foreach(string name in new[]{"Message","Warning","Error"}) h.Patch(AccessTools.Method(typeof(Log),name,new[]{typeof(string)}),prefix:new HarmonyMethod(typeof(Program),nameof(LogMessage)));
  MP.game=Empty<MultiplayerGame>(); MP.game.gameComp=new MultiplayerGameComp{multifaction=true}; MP.session=Empty<MultiplayerSession>(); MP.session.client=new Wire();
  var poMod=AccessTools.TypeByName("PerformanceOptimizer.PerformanceOptimizerMod");
  var tm=Empty<TickManager>();AccessTools.Field(poMod,"tickManager").SetValue(null,tm);
  TestPlantReloadRisk(tm);
  var single=AccessTools.TypeByName("PerformanceOptimizer.Optimization_Precept_RoleSingle_RecacheActivity");
  var multi=AccessTools.TypeByName("PerformanceOptimizer.Optimization_Precept_RoleMulti_RecacheActivity");
  if(!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PO_COMPAT_TEST")))
  {
   Assembly.LoadFrom(Environment.GetEnvironmentVariable("PO_COMPAT_TEST"));
   var compat=AccessTools.TypeByName("Multiplayer.Compat.PerformanceOptimizer");
   var ctor=AccessTools.Constructor(compat,new[]{typeof(ModContentPack)});
   bool ambiguous=false; try { AccessTools.DeclaredMethod("Multiplayer.Client.Autosaving:SaveGameToFile_Overwrite"); } catch(AmbiguousMatchException) { ambiguous=true; }
   Check(ambiguous,"unpatched autosave lookup reproduces the compatibility initialization failure");
   InitCompatibilityRepair.Install();
   Check(Harmony.GetPatchInfo(ctor)?.Owners.Contains("angelajfisher.performanceoptimizer.init")==true,"actual compatibility constructor is transpiled");
   ctor.Invoke(new object[]{null});
   var snapshotType=typeof(GameDataSnapshot);
   var target=AccessTools.DeclaredMethod(typeof(Autosaving),"SaveGameToFile_Overwrite",new[]{typeof(string),snapshotType});
   var patches=Harmony.GetPatchInfo(target);
   Check(patches!=null && patches.Prefixes.Any(p=>p.PatchMethod.Name=="PreSaveToFile") && patches.Postfixes.Any(p=>p.PatchMethod.Name=="PostSaveToFile"),"actual compatibility constructor installs autosave guards on the snapshot overload");
   Check(Harmony.GetPatchInfo(AccessTools.Method(typeof(GameComponentUtility),"FinalizeInit"))?.Postfixes.Any(p=>p.PatchMethod.Name=="RefreshCachePrefix")==true,"cache reset after load is installed");
   var settings=AccessTools.TypeByName("PerformanceOptimizer.PerformanceOptimizerSettings");
   Check(Harmony.GetPatchInfo(AccessTools.DeclaredMethod(settings,"Initialize"))?.Postfixes.Any(p=>p.PatchMethod.Name=="PostPerformanceOptimizerInitialize")==true,"interface/simulation cache separation initializer is installed");
   var throttleField=AccessTools.Field(settings,"throttles");
   var fixtureThrottles=(System.Collections.IList)Activator.CreateInstance(throttleField.FieldType);
   fixtureThrottles.Add(Activator.CreateInstance(single));
   var forbidden=AccessTools.TypeByName("PerformanceOptimizer.Optimization_ForbidUtility_IsForbidden");
   fixtureThrottles.Add(Activator.CreateInstance(forbidden));
   throttleField.SetValue(null,fixtureThrottles);
   AccessTools.DeclaredMethod(compat,"PostPerformanceOptimizerInitialize").Invoke(null,null);
   Check(Harmony.GetPatchInfo(AccessTools.DeclaredMethod(forbidden,"Prefix"))?.Transpilers.Any(p=>p.PatchMethod.Name=="SeparateCachesTranspiler")==true,"actual compatibility initializer instruments optimizer simulation/interface cache access");
  }
  TestType(single,typeof(Precept_RoleSingle),h,false);
  CompatibilityMod.Install();
  Check(Harmony.GetPatchInfo(AccessTools.Method(single,"Prefix"))?.Owners.Contains("angelajfisher.performanceoptimizer.roles")==true,"single-role optimizer prefix is guarded");
  Check(Harmony.GetPatchInfo(AccessTools.Method(multi,"Prefix"))?.Owners.Contains("angelajfisher.performanceoptimizer.roles")==true,"multi-role optimizer prefix is guarded");
  TestType(single,typeof(Precept_RoleSingle),h,true);
  TestType(multi,typeof(Precept_RoleMulti),h,true);
  Console.WriteLine("PO role guard: "+checks+" checks passed");
 }
 sealed class Wire:ConnectionBase {protected override void SendRaw(byte[] raw,bool reliable=true){}protected override void OnClose(ServerDisconnectPacket? packet){}}
}
