using System;using System.Reflection;using System.Runtime.CompilerServices;using System.Runtime.Serialization;using System.Collections;using System.Collections.Generic;using System.Reflection.Emit;using HarmonyLib;using Verse;using Verse.AI;
class Regression {
 static bool mp;static int calls,checks;static float source;
 static bool Mp(ref bool __result){__result=mp;return false;}static bool Skip()=>false;
 [MethodImpl(MethodImplOptions.NoInlining)] static float Core(){calls++;return source;}
 static IEnumerable<CodeInstruction> Body(IEnumerable<CodeInstruction> code){yield return new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(Regression),"Core"));yield return new CodeInstruction(OpCodes.Ret);}
 static void Other(ref float __result){__result*=.5f;}
 static object Empty(Type t)=>FormatterServices.GetUninitializedObject(t);
 static void Check(bool b,string n){if(!b)throw new Exception(n);checks++;Console.WriteLine("PASS "+n);}
 static void Main(string[] args){
 var a=Assembly.LoadFrom(args[0]);var api=Assembly.LoadFrom(args[1]);Assembly.LoadFrom(args[2]);var po=Assembly.LoadFrom(args[3]);
 var t=po.GetType("PerformanceOptimizer.Optimization_MentalBreaker_BreakThresholdExtreme",true);var pre=AccessTools.Method(t,"Prefix");var post=AccessTools.Method(t,"Postfix");var cache=(IDictionary)AccessTools.Field(t,"cachedResults").GetValue(null);
 var fixture=new Harmony("fixture.threshold");fixture.Patch(AccessTools.Method(typeof(Log),"Message",new[]{typeof(string)}),new HarmonyMethod(typeof(Regression),"Skip"));fixture.Patch(AccessTools.PropertyGetter(api.GetType("Multiplayer.API.MP",true),"IsInMultiplayer"),new HarmonyMethod(typeof(Regression),"Mp"));
 var tm=(TickManager)Empty(typeof(TickManager));var ticks=AccessTools.Field(typeof(TickManager),"ticksGameInt");ticks.SetValue(tm,1000);AccessTools.Field(po.GetType("PerformanceOptimizer.PerformanceOptimizerMod",true),"tickManager").SetValue(null,tm);AccessTools.Field(t,"refreshRateStatic").SetValue(null,300);
 var pawn=(Pawn)Empty(typeof(Pawn));pawn.thingIDNumber=42;pawn.def=(ThingDef)Empty(typeof(ThingDef));var breaker=(MentalBreaker)Empty(typeof(MentalBreaker));AccessTools.Field(typeof(MentalBreaker),"pawn").SetValue(breaker,pawn);var target=AccessTools.PropertyGetter(typeof(MentalBreaker),"BreakThresholdExtreme");
 fixture.Patch(target,transpiler:new HarmonyMethod(typeof(Regression),"Body"));var optimizer=new Harmony("test.po.threshold");optimizer.Patch(target,prefix:new HarmonyMethod(pre){priority=int.MaxValue},postfix:new HarmonyMethod(post){priority=int.MinValue});var other=new Harmony("test.other.threshold");other.Patch(target,postfix:new HarmonyMethod(typeof(Regression),"Other"));
 source=.2f;Check(Math.Abs(breaker.BreakThresholdExtreme-.1f)<.000001&&calls==1,"actual PO chain caches threshold including other-mod result");source=.1f;Check(Math.Abs(breaker.BreakThresholdExtreme-.1f)<.000001&&calls==1,"warm cache returns stale threshold");
 cache.Clear();Check(Math.Abs(breaker.BreakThresholdExtreme-.05f)<.000001&&calls==2,"cold peer calculates different threshold at same tick");source=.2f;
 var fix=a.GetType("MenuMultiplayerFix.MentalThresholdCachePatch",true);var h=new Harmony("test.fix.threshold");AccessTools.Method(fix,"Install").Invoke(null,new object[]{h});mp=true;
 Check(Math.Abs(breaker.BreakThresholdExtreme-.1f)<.000001&&calls==3,"MP bypasses warm cache and preserves other-mod calculation");source=.3f;Check(Math.Abs(breaker.BreakThresholdExtreme-.15f)<.000001&&calls==4,"same-tick threshold change observed");
 Check(cache.Count==1,"MP creates no additional cache entry");mp=false;Check(Math.Abs(breaker.BreakThresholdExtreme-.05f)<.000001&&calls==4,"single-player cache untouched by MP queries");ticks.SetValue(tm,1300);Check(Math.Abs(breaker.BreakThresholdExtreme-.15f)<.000001&&calls==5,"single-player refresh still works");
 mp=true;cache.Clear();source=.4f;Check(Math.Abs(breaker.BreakThresholdExtreme-.2f)<.000001&&cache.Count==0,"MP cold cache requires no state allocation");
 optimizer.UnpatchAll("test.po.threshold");optimizer.Patch(target,prefix:new HarmonyMethod(pre){priority=int.MaxValue},postfix:new HarmonyMethod(post){priority=int.MinValue});source=.1f;Check(Math.Abs(breaker.BreakThresholdExtreme-.05f)<.000001&&cache.Count==0,"later wrapper rebuild preserves bypass");
 Check(Harmony.GetPatchInfo(target).Postfixes.Count==3,"optimizer and other-mod registrations preserved");Console.WriteLine("ALL "+checks+" CHECKS PASSED");
 }
}
