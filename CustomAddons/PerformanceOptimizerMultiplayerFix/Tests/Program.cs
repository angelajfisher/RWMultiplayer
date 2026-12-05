using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Collections.Generic;
using HarmonyLib;
using Multiplayer.Client;
using Multiplayer.Client.Comp;
using Multiplayer.Common;
using Multiplayer.Common.Networking.Packet;
using PerformanceOptimizerMultiplayerFix;
using RimWorld;
using Verse;
using Verse.AI;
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
 static int observedInterval, speedCalls;
 static float fakeSpeed;
 static bool ObserveInterval(int period, ref bool __result) { observedInterval=period; __result=false; return false; }
 static bool FakeSpeed(ref float __result) { speedCalls++; __result=fakeSpeed; return false; }
 static bool UnknownCostPrefix() => true;
 static void UnknownCostPostfix() { }
 static void TestOptimizations(Harmony h)
 {
  var game=Empty<Game>(); var control=new OptimizationControls(game); AccessTools.Field(typeof(Game),"components").SetValue(game,new List<GameComponent>{control}); Current.Game=game;
  var player=Empty<Faction>(); player.def=new FactionDef{isPlayer=true};
  var enemy=Empty<Faction>(); enemy.def=new FactionDef{isPlayer=false};
  var pawn=Empty<Pawn>(); AccessTools.Field(typeof(Pawn),"mapIndexOrState").SetValue(pawn,(sbyte)-1); AccessTools.Field(typeof(Pawn),"factionInt").SetValue(pawn,enemy);
  pawn.mindState=Empty<Pawn_MindState>(); pawn.mindState.duty=Empty<PawnDuty>();
  JobDefOf.Wait=Empty<JobDef>(); JobDefOf.Wait_Combat=Empty<JobDef>(); DutyDefOf.AssaultColony=Empty<DutyDef>(); pawn.mindState.duty.def=DutyDefOf.AssaultColony;
  var driver=Empty<JobDriver_Wait>(); driver.pawn=pawn; driver.job=Empty<Job>(); driver.job.def=JobDefOf.Wait;
  Check(RaidOptimization.Interval(driver)==12,"assaulting non-player raider wait checks use 12 ticks");
  driver.job.def=JobDefOf.Wait_Combat; Check(RaidOptimization.Interval(driver)==4,"combat wait retains the original cadence"); driver.job.def=JobDefOf.Wait;
  AccessTools.Field(typeof(Pawn),"factionInt").SetValue(pawn,player); Check(RaidOptimization.Interval(driver)==4,"player pawns retain the original cadence");
  AccessTools.Field(typeof(Pawn),"factionInt").SetValue(pawn,enemy); pawn.mindState.duty.def=Empty<DutyDef>(); Check(RaidOptimization.Interval(driver)==4,"other hostile duties retain the original cadence");
  pawn.mindState.duty.def=DutyDefOf.AssaultColony; control.raidWait=false; Check(RaidOptimization.Interval(driver)==4,"shared raid toggle disables the optimization"); control.raidWait=true;
  h.Patch(AccessTools.Method(typeof(GenTicks),nameof(GenTicks.IsTickIntervalDelta),new[]{typeof(int),typeof(int),typeof(int)}),prefix:new HarmonyMethod(typeof(Program),nameof(ObserveInterval)));
  RaidOptimization.Install();
  var action=AccessTools.DeclaredMethod(typeof(JobDriver_Wait),"<MakeNewToils>b__3_1");
  observedInterval=0; action.Invoke(driver,new object[]{1}); Check(observedInterval==12,"actual patched wait action passes 12 to the game's interval check");
  control.raidWait=false; action.Invoke(driver,new object[]{1}); Check(observedInterval==4,"actual patched wait action restores vanilla cadence when disabled"); control.raidWait=true;
  bool rejected=false; try { RaidOptimization.Transpile(new List<CodeInstruction>()).ToList(); } catch(InvalidOperationException) { rejected=true; } Check(rejected,"changed wait IL fails closed");
  var cardinal=AccessTools.PropertyGetter(typeof(Pawn),nameof(Pawn.TicksPerMoveCardinal)); var diagonal=AccessTools.PropertyGetter(typeof(Pawn),nameof(Pawn.TicksPerMoveDiagonal));
  h.Patch(cardinal,prefix:new HarmonyMethod(typeof(Program),nameof(FakeSpeed))); h.Patch(diagonal,prefix:new HarmonyMethod(typeof(Program),nameof(FakeSpeed)));
  AsyncTimeComp.tickingMap=Empty<Map>(); fakeSpeed=15; speedCalls=0;
  MovementOptimization.Begin(pawn,out int outer); Check(outer>0,"movement reuse starts a simulation-scoped frame");
  Check(MovementOptimization.CaptureCardinal(pawn)==15 && speedCalls==1,"original movement speed is evaluated once");
  fakeSpeed=20; Check(MovementOptimization.Cardinal(pawn)==15 && speedCalls==1,"VEF reuses the same pawn and direction within the calculation");
  Check(MovementOptimization.Diagonal(pawn)==20 && speedCalls==2,"different direction evaluates normally");
  var positionField=AccessTools.Field(typeof(Thing),"positionInt"); var previousPosition=pawn.Position; positionField.SetValue(pawn,new IntVec3(9,0,9));
  Check(MovementOptimization.Cardinal(pawn)==20 && speedCalls==3,"movement after a position change evaluates normally"); positionField.SetValue(pawn,previousPosition);
  MovementOptimization.Begin(pawn,out int inner); fakeSpeed=30; MovementOptimization.CaptureCardinal(pawn); Check(MovementOptimization.Cardinal(pawn)==30,"nested cell calculations use independent frames");
  MovementOptimization.End(null,inner); Check(MovementOptimization.Cardinal(pawn)==15,"outer calculation is restored after nesting");
  control.movement=false; MovementOptimization.Begin(pawn,out int suppressedNested); fakeSpeed=35;
  Check(suppressedNested==-1 && MovementOptimization.Cardinal(pawn)==35,"disabled nested calculation cannot read the outer frame");
  MovementOptimization.End(null,suppressedNested); control.movement=true;
  Check(MovementOptimization.Cardinal(pawn)==15,"outer frame survives a disabled nested calculation");
  var exception=new InvalidOperationException("fixture"); Check(ReferenceEquals(MovementOptimization.End(exception,outer),exception),"movement finalizer preserves exceptions");
  fakeSpeed=40; Check(MovementOptimization.Cardinal(pawn)==40,"movement reuse ends with the calculation");
  control.movement=false; MovementOptimization.Begin(pawn,out int disabled); Check(disabled==0,"shared movement toggle disables reuse");
  control.movement=true; AsyncTimeComp.tickingMap=null; Current.ProgramState=ProgramState.Playing; MovementOptimization.Begin(pawn,out int uiScope); Check(uiScope==0,"interface movement never reuses simulation values");
  AsyncTimeComp.tickingMap=Empty<Map>(); var nested=new int[33]; for(int i=0;i<nested.Length;i++) MovementOptimization.Begin(pawn,out nested[i]);
  Check(nested[32]==-1,"movement recursion beyond the bounded scope falls back safely");
  for(int i=nested.Length-1;i>=0;i--) MovementOptimization.End(null,nested[i]); AsyncTimeComp.tickingMap=null;
  var cost=AccessTools.DeclaredMethod(typeof(Pawn_PathFollower),"CostToMoveIntoCell",new[]{typeof(Pawn),typeof(IntVec3)});
  var rewritten=MovementOptimization.TranspileCost(PatchProcessor.GetOriginalInstructions(cost)).ToList();
  Check(rewritten.Count(i=>i.Calls(AccessTools.Method(typeof(MovementOptimization),nameof(MovementOptimization.CaptureCardinal))))==1,"actual game movement method is rewritten at the cardinal speed read");
  rejected=false; try { MovementOptimization.TranspileCost(new List<CodeInstruction>()).ToList(); } catch(InvalidOperationException) { rejected=true; } Check(rejected,"changed movement IL fails closed");
  var vefPath=Environment.GetEnvironmentVariable("VEF_TEST");
  if(!string.IsNullOrEmpty(vefPath))
  {
   Assembly.LoadFrom(vefPath); var vef=AccessTools.TypeByName("VEF.AnimalBehaviours.VanillaExpandedFramework_Pawn_PathFollower_CostToMoveIntoCell_Patch");
   var method=AccessTools.DeclaredMethod(vef,"DisablePathCostForFloatingCreatures"); var edited=MovementOptimization.TranspileVef(PatchProcessor.GetOriginalInstructions(method)).ToList();
   Check(edited.Count(i=>i.Calls(AccessTools.Method(typeof(MovementOptimization),nameof(MovementOptimization.Cardinal))))==2 && edited.Count(i=>i.Calls(AccessTools.Method(typeof(MovementOptimization),nameof(MovementOptimization.Diagonal))))==2,"actual installed VEF postfix has exactly the expected four reusable speed reads");
   h.Patch(cost,postfix:new HarmonyMethod(method));
   var phase=AccessTools.TypeByName("VEF.Hediffs.PhasingPatches");
   h.Patch(cost,transpiler:new HarmonyMethod(AccessTools.DeclaredMethod(phase,"CostToMoveIntoCell_Transpile")));
   var doorPath=Environment.GetEnvironmentVariable("DOOR_TEST");
   if(!string.IsNullOrEmpty(doorPath))
   {
    Assembly.LoadFrom(doorPath); var door=AccessTools.TypeByName("SyrDoorMats.CostToMoveIntoCellPatch");
    h.Patch(cost,postfix:new HarmonyMethod(AccessTools.DeclaredMethod(door,"CostToMoveIntoCell_Postfix")));
   }
   MovementOptimization.Install();
   Check(Harmony.GetPatchInfo(cost)?.Prefixes.Any(p=>p.owner=="angelajfisher.performanceoptimizer.movement") == true,"scoped movement hook installs alongside the actual VEF postfix");
   Check(Harmony.GetPatchInfo(method)?.Transpilers.Any(p=>p.owner=="angelajfisher.performanceoptimizer.movement") == true,"actual VEF postfix receives the guarded reuse rewrite");
   new Harmony("angelajfisher.performanceoptimizer.movement").UnpatchAll("angelajfisher.performanceoptimizer.movement");
   var unknown=AccessTools.Method(typeof(Program),nameof(UnknownCostPrefix)); h.Patch(cost,prefix:new HarmonyMethod(unknown)); MovementOptimization.Install();
   Check(Harmony.GetPatchInfo(cost)?.Prefixes.Any(p=>p.owner=="angelajfisher.performanceoptimizer.movement") != true,"unknown movement prefix prevents unsafe optimization installation");
   h.Unpatch(cost,unknown);
   var unknownPost=AccessTools.Method(typeof(Program),nameof(UnknownCostPostfix)); h.Patch(cost,postfix:new HarmonyMethod(unknownPost)); MovementOptimization.Install();
   Check(Harmony.GetPatchInfo(cost)?.Prefixes.Any(p=>p.owner=="angelajfisher.performanceoptimizer.movement") != true,"unknown movement postfix prevents unsafe optimization installation");
   h.Unpatch(cost,unknownPost);
  }
  var savePath=Path.Combine(Path.GetTempPath(),"po-optimization-settings-fixture.xml");
  control.raidWait=false; control.movement=false; Scribe.saver.InitSaving(savePath,"optimizer"); control.ExposeData(); Scribe.saver.FinalizeSaving();
  var loaded=new OptimizationControls(game); Scribe.loader.InitLoading(savePath); loaded.ExposeData(); Scribe.loader.ForceStop();
  Check(!loaded.raidWait && !loaded.movement,"both optimization settings survive the actual save/load serialization");
  File.WriteAllText(savePath,"<optimizer />"); loaded=new OptimizationControls(game); Scribe.loader.InitLoading(savePath); loaded.ExposeData(); Scribe.loader.ForceStop();
  Check(loaded.raidWait && loaded.movement,"older saves default both shared optimizations on");
  var gameComponents=(List<GameComponent>)AccessTools.Field(typeof(Game),"components").GetValue(game);
  gameComponents.Clear(); gameComponents.Add(loaded); loaded.FinalizeInit();
  Check(ReferenceEquals(OptimizationControls.Current,loaded),"reloaded game component replaces the cached shared controls");
  File.Delete(savePath);
  new Harmony("angelajfisher.performanceoptimizer.raidwait").UnpatchAll("angelajfisher.performanceoptimizer.raidwait");
 }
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
  TestOptimizations(h);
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
