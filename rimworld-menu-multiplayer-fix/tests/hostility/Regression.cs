using System;
using System.Collections;
using System.Reflection;
using System.Runtime.Serialization;
using HarmonyLib;
using Multiplayer.API;
using RimWorld;
using Verse;

class Regression {
 static bool mp;static int checks;
 static bool Mp(ref bool __result){__result=mp;return false;}
 static bool SkipLog()=>false;
 static void Check(bool ok,string name){if(!ok)throw new Exception(name);checks++;Console.WriteLine("PASS "+name);}
 static object Empty(Type t)=>FormatterServices.GetUninitializedObject(t);
 static bool Call(MethodInfo m,Pawn p)=>(bool)m.Invoke(null,new object[]{p});
 static void Main(string[] args){
  var own=Assembly.LoadFrom(args[0]);var api=Assembly.LoadFrom(args[1]);var po=Assembly.LoadFrom(args[2]);
  var fixture=new Harmony("fixture.hostility");
  fixture.Patch(AccessTools.Method(typeof(Log),"Message",new[]{typeof(string)}),prefix:new HarmonyMethod(typeof(Regression),nameof(SkipLog)));
  fixture.Patch(AccessTools.PropertyGetter(api.GetType("Multiplayer.API.MP",true),"IsInMultiplayer"),prefix:new HarmonyMethod(typeof(Regression),nameof(Mp)));
  var type=po.GetType("PerformanceOptimizer.Optimization_JobGiver_ConfigurableHostilityResponse",true);
  var original=AccessTools.DeclaredMethod(type,"Prefix");var cache=(IDictionary)AccessTools.Field(type,"cachedResults").GetValue(null);
  var tm=(TickManager)Empty(typeof(TickManager));AccessTools.Field(typeof(TickManager),"ticksGameInt").SetValue(tm,1000);
  AccessTools.Field(po.GetType("PerformanceOptimizer.PerformanceOptimizerMod",true),"tickManager").SetValue(null,tm);
  AccessTools.Field(type,"refreshRateStatic").SetValue(null,30);
  var pawn=(Pawn)Empty(typeof(Pawn));pawn.thingIDNumber=42;pawn.def=(ThingDef)Empty(typeof(ThingDef));
  mp=false;Check(Call(original,pawn)&&cache.Count==1,"optimizer allows first single-player check");
  Check(!Call(original,pawn)&&cache.Count==1,"optimizer throttles repeated single-player check");
  var fix=own.GetType("MenuMultiplayerFix.HostilityCachePatch",true);
  AccessTools.Method(fix,"Install").Invoke(null,new object[]{new Harmony("test.hostility")});
  var target=AccessTools.DeclaredMethod(typeof(JobGiver_ConfigurableHostilityResponse),"TryGiveJob",new[]{typeof(Pawn)});
  Check(Harmony.GetPatchInfo(target)?.Postfixes.Count>0,"actual hostility job giver wrapper rebuilt");
  mp=true;Check(Call(original,pawn)&&Call(original,pawn)&&cache.Count==1,"multiplayer checks always run without cache writes");
  mp=false;Check(!Call(original,pawn),"single-player throttling retained after multiplayer calls");
  Console.WriteLine("ALL "+checks+" CHECKS PASSED");
 }
}
