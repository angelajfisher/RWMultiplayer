using System;using System.Reflection;using System.Runtime.CompilerServices;using System.Runtime.Serialization;using System.Collections;using HarmonyLib;using Verse;using RimWorld;using System.Collections.Generic;using System.Reflection.Emit;
class Regression {
 static bool mp;static int checks,plantCalls,intRate,socialCalls;static float floatRate;static RandomSocialMode mode;
 static bool Mp(ref bool __result){__result=mp;return false;}static bool Skip()=>false;
 static object Empty(Type t)=>FormatterServices.GetUninitializedObject(t);
 static void Check(bool b,string n){if(!b)throw new Exception(n);checks++;Console.WriteLine("PASS "+n);}
 [MethodImpl(MethodImplOptions.NoInlining)] static void PlantBody(int i,float f){plantCalls++;intRate=i;floatRate=f;}
 [MethodImpl(MethodImplOptions.NoInlining)] static RandomSocialMode SocialBody(){socialCalls++;return mode;}
 static IEnumerable<CodeInstruction> FakePlant(IEnumerable<CodeInstruction> code){yield return new CodeInstruction(OpCodes.Ldc_I4,2000);yield return new CodeInstruction(OpCodes.Ldc_R4,2000f);yield return new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(Regression),"PlantBody"));yield return new CodeInstruction(OpCodes.Ret);}
 static IEnumerable<CodeInstruction> FakeSocial(IEnumerable<CodeInstruction> code){yield return new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(Regression),"SocialBody"));yield return new CodeInstruction(OpCodes.Ret);}
 static void Main(string[] args){
 var a=Assembly.LoadFrom(args[0]);var api=Assembly.LoadFrom(args[1]);Assembly.LoadFrom(args[2]);var po=Assembly.LoadFrom(args[3]);var fix=a.GetType("MenuMultiplayerFix.PlantSocialCachePatch",true);
 var fixture=new Harmony("fixture.plantsocial");fixture.Patch(AccessTools.Method(typeof(Log),"Message",new[]{typeof(string)}),new HarmonyMethod(typeof(Regression),"Skip"));fixture.Patch(AccessTools.PropertyGetter(api.GetType("Multiplayer.API.MP",true),"IsInMultiplayer"),new HarmonyMethod(typeof(Regression),"Mp"));
 var tm=(TickManager)Empty(typeof(TickManager));var ticks=AccessTools.Field(typeof(TickManager),"ticksGameInt");ticks.SetValue(tm,1000);AccessTools.Field(po.GetType("PerformanceOptimizer.PerformanceOptimizerMod",true),"tickManager").SetValue(null,tm);
 var pt=po.GetType("PerformanceOptimizer.Optimization_Plant_TickLong",true);AccessTools.Field(pt,"refreshRateStatic").SetValue(null,6000);
 var def=(ThingDef)Empty(typeof(ThingDef));var plant=(Plant)Empty(typeof(Plant));plant.def=def;plant.thingIDNumber=41;
 ((HashSet<ThingDef>)AccessTools.Field(pt,"throttledPlants").GetValue(null)).Add(def);var pc=(IDictionary)AccessTools.Field(pt,"cachedResults").GetValue(null);
 var target=AccessTools.Method(typeof(Plant),"TickLong");fixture.Patch(target,transpiler:new HarmonyMethod(typeof(Regression),"FakePlant"){priority=Priority.First});
 var original=new Harmony("test.po");original.Patch(target,prefix:new HarmonyMethod(AccessTools.Method(pt,"Prefix")),transpiler:new HarmonyMethod(AccessTools.Method(pt,"Transpiler")){priority=Priority.Last});
 plant.TickLong();Check(plantCalls==1&&intRate==6000&&floatRate==6000f,"actual PO plant transpiler supplies throttle increments");ticks.SetValue(tm,3000);plant.TickLong();Check(plantCalls==1,"actual warm plant cache skips next long tick before fix");
 var h=new Harmony("test.plantsocial.fix");AccessTools.Method(fix,"InstallPlants").Invoke(null,new object[]{h});mp=true;plant.TickLong();Check(plantCalls==2&&intRate==2000&&floatRate==2000f,"MP warm-cache plant runs with both vanilla increments in rebuilt caller");
 Check((int)pc[41]==1000,"MP plant does not mutate optimizer schedule");ticks.SetValue(tm,5000);plant.TickLong();Check(plantCalls==3&&intRate==2000,"next MP long tick runs normally");pc.Clear();plant.TickLong();Check(plantCalls==4&&pc.Count==0,"MP cold cache does not seed schedule");
 mp=false;plant.TickLong();Check(plantCalls==5&&intRate==6000&&floatRate==6000f&&pc.Count==1,"single-player throttle increments and cache restored");plant.TickLong();Check(plantCalls==5,"single-player still skips throttled updates");
 var st=po.GetType("PerformanceOptimizer.Optimization_Pawn_InteractionsTracker_CurrentSocialMode",true);AccessTools.Field(st,"refreshRateStatic").SetValue(null,30);var cache=(IDictionary)AccessTools.Field(st,"cachedResults").GetValue(null);
 var pawn=(Pawn)Empty(typeof(Pawn));pawn.thingIDNumber=42;var tracker=new Pawn_InteractionsTracker(pawn);var getter=AccessTools.PropertyGetter(typeof(Pawn_InteractionsTracker),"CurrentSocialMode");
 fixture.Patch(getter,transpiler:new HarmonyMethod(typeof(Regression),"FakeSocial"));original.Patch(getter,prefix:new HarmonyMethod(AccessTools.Method(st,"Prefix")),postfix:new HarmonyMethod(AccessTools.Method(st,"Postfix")));
 Func<RandomSocialMode> read=()=> (RandomSocialMode)getter.Invoke(tracker,null);
 mode=RandomSocialMode.Off;Check(read()==mode&&socialCalls==1,"actual social cache seeded Off");mode=RandomSocialMode.Normal;Check(read()==RandomSocialMode.Off&&socialCalls==1,"stale social mode reproduced before fix");
 AccessTools.Method(fix,"InstallSocial").Invoke(null,new object[]{h});mp=true;Check(read()==RandomSocialMode.Normal&&socialCalls==2,"MP social getter bypasses stale cache");mode=RandomSocialMode.Quiet;Check(read()==mode&&socialCalls==3,"same-tick social mode changes observed");
 mp=false;Check(read()==RandomSocialMode.Off&&socialCalls==3,"SP cache untouched by MP reads");mp=true;cache.Clear();Check(read()==mode&&cache.Count==0,"MP cold social cache works without state allocation");
 // Rebuild both chains again, as another mod might, and verify hooks remain effective.
 original.UnpatchAll("test.po");original.Patch(target,prefix:new HarmonyMethod(AccessTools.Method(pt,"Prefix")),transpiler:new HarmonyMethod(AccessTools.Method(pt,"Transpiler")){priority=Priority.Last});plant.TickLong();Check(intRate==2000&&floatRate==2000f,"later plant wrapper rebuild preserves bypass");
 original.Patch(getter,prefix:new HarmonyMethod(AccessTools.Method(st,"Prefix")),postfix:new HarmonyMethod(AccessTools.Method(st,"Postfix")));mode=RandomSocialMode.SuperActive;Check(read()==mode&&cache.Count==0,"later social wrapper rebuild preserves bypass");
 Console.WriteLine("ALL "+checks+" CHECKS PASSED");}
}
