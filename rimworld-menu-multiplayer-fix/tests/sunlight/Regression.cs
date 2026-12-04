using System;using System.Reflection;using System.Runtime.CompilerServices;using System.Runtime.Serialization;using System.Collections;using HarmonyLib;using Verse;
class Regression {
 static bool mp,ui;static int calls,checks;static float sun;
 static bool Mp(ref bool __result){__result=mp;return false;}static bool UI(ref bool __result){__result=ui;return false;}static bool Skip(){return false;}
 [MethodImpl(MethodImplOptions.NoInlining)] static float Sun(Map map){calls++;return sun;}
 static void Dim(ref float __result){__result*=0.5f;}
 static void Check(bool b,string n){if(!b)throw new Exception(n);checks++;Console.WriteLine("PASS "+n);}
 static object Empty(Type t)=>FormatterServices.GetUninitializedObject(t);
 static void Main(string[] args){
 var a=Assembly.LoadFrom(args[0]);var api=Assembly.LoadFrom(args[1]);var core=Assembly.LoadFrom(args[2]);var po=Assembly.LoadFrom(args[3]);var t=po.GetType("PerformanceOptimizer.Optimization_GenCelestial_CurCelestialSunGlow",true);var prefix=AccessTools.Method(t,"Prefix");var postfix=AccessTools.Method(t,"Postfix");
 var fixture=new Harmony("fixture.sun");fixture.Patch(AccessTools.Method(typeof(Log),"Message",new[]{typeof(string)}),new HarmonyMethod(typeof(Regression),"Skip"));fixture.Patch(AccessTools.PropertyGetter(api.GetType("Multiplayer.API.MP",true),"IsInMultiplayer"),new HarmonyMethod(typeof(Regression),"Mp"));fixture.Patch(AccessTools.PropertyGetter(core.GetType("Multiplayer.Client.Multiplayer",true),"InInterface"),new HarmonyMethod(typeof(Regression),"UI"));
 var tm=(TickManager)Empty(typeof(TickManager));AccessTools.Field(typeof(TickManager),"ticksGameInt").SetValue(tm,1000);AccessTools.Field(po.GetType("PerformanceOptimizer.PerformanceOptimizerMod",true),"tickManager").SetValue(null,tm);AccessTools.Field(t,"refreshRateStatic").SetValue(null,60);
 var cache=(IDictionary)AccessTools.Field(t,"cachedResults").GetValue(null);var map=(Map)Empty(typeof(Map));var target=AccessTools.Method(typeof(Regression),"Sun");
 var original=new Harmony("test.actual.optimizer");original.Patch(target,new HarmonyMethod(prefix){priority=int.MaxValue},new HarmonyMethod(postfix){priority=int.MinValue});var dim=new Harmony("test.other.mod");dim.Patch(target,postfix:new HarmonyMethod(typeof(Regression),"Dim"));
 sun=0.8f;Check(Math.Abs(Sun(map)-0.4f)<0.00001f&&calls==1,"actual optimizer pipeline caches other-mod adjusted sunlight");sun=0.2f;Check(Math.Abs(Sun(map)-0.4f)<0.00001f&&calls==1,"actual cache reproduces stale sunlight before fix");
 var h=new Harmony("test.sun.fix");var patch=a.GetType("MenuMultiplayerFix.SunlightCachePatch",true);AccessTools.Method(patch,"Install").Invoke(null,new object[]{h});
 h.Patch(target,postfix:new HarmonyMethod(patch,"PipelineMarker"));mp=true;ui=false;Check(Math.Abs(Sun(map)-0.1f)<0.00001f&&calls==2,"MP simulation bypasses stale cache in existing patch chain");sun=0.6f;Check(Math.Abs(Sun(map)-0.3f)<0.00001f&&calls==3,"same-tick simulation recomputes sunlight and keeps other mod effect");
 var entry=cache[map];Check(Math.Abs((float)AccessTools.Field(entry.GetType(),"cachedValue").GetValue(entry)-0.4f)<0.00001f,"simulation bypass leaves UI cache untouched");
 ui=true;Check(Math.Abs(Sun(map)-0.4f)<0.00001f&&calls==3,"multiplayer UI retains caching");ui=false;mp=false;Check(Math.Abs(Sun(map)-0.4f)<0.00001f&&calls==3,"single-player retains caching");
 AccessTools.Field(typeof(TickManager),"ticksGameInt").SetValue(tm,1060);Check(Math.Abs(Sun(map)-0.3f)<0.00001f&&calls==4,"single-player cache refresh still works");
 cache.Clear();mp=true;sun=0.9f;Check(Math.Abs(Sun(map)-0.45f)<0.00001f&&cache.Count==0,"MP cold cache needs no state and does not allocate entries");
 Check(Harmony.GetPatchInfo(target).Postfixes.Count==3,"unrelated optimizer and other-mod hook registrations remain");
 // Newly rebuilt Harmony chain must also see the bypass.
 original.UnpatchAll("test.actual.optimizer");original.Patch(target,new HarmonyMethod(prefix){priority=int.MaxValue},new HarmonyMethod(postfix){priority=int.MinValue});sun=0.7f;Check(Math.Abs(Sun(map)-0.35f)<0.00001f,"rebuilt optimizer chain retains bypass");
 h.UnpatchAll("test.sun.fix");original.UnpatchAll("test.actual.optimizer");dim.UnpatchAll("test.other.mod");fixture.UnpatchAll("fixture.sun");Console.WriteLine("ALL "+checks+" CHECKS PASSED");
 }}
