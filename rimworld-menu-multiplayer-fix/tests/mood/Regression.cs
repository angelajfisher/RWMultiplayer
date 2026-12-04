using System;using System.Reflection;using System.Runtime.CompilerServices;using System.Runtime.Serialization;using System.Collections;using HarmonyLib;using Verse;using RimWorld;using System.Collections.Generic;using System.Reflection.Emit;
class Regression {
 static bool mp,ui;static int calls,checks;static float sun;
 static bool Mp(ref bool __result){__result=mp;return false;}static bool UI(ref bool __result){__result=ui;return false;}static bool Skip(){return false;}
 [MethodImpl(MethodImplOptions.NoInlining)] static float CoreMood(){calls++;return sun;}
 static IEnumerable<CodeInstruction> FakeThoughtBody(IEnumerable<CodeInstruction> code){yield return new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(Regression),"CoreMood"));yield return new CodeInstruction(OpCodes.Ret);}
 static void Dim(ref float __result){__result*=0.5f;}
 static void Check(bool b,string n){if(!b)throw new Exception(n);checks++;Console.WriteLine("PASS "+n);}
 static object Empty(Type t)=>FormatterServices.GetUninitializedObject(t);
 static void Main(string[] args){
 var a=Assembly.LoadFrom(args[0]);var api=Assembly.LoadFrom(args[1]);var core=Assembly.LoadFrom(args[2]);var po=Assembly.LoadFrom(args[3]);var t=po.GetType("PerformanceOptimizer.Optimization_ThoughtHandler_TotalMoodOffset",true);var prefix=AccessTools.Method(t,"Prefix");var postfix=AccessTools.Method(t,"Postfix");
 var fixture=new Harmony("fixture.sun");fixture.Patch(AccessTools.Method(typeof(Log),"Message",new[]{typeof(string)}),new HarmonyMethod(typeof(Regression),"Skip"));fixture.Patch(AccessTools.PropertyGetter(api.GetType("Multiplayer.API.MP",true),"IsInMultiplayer"),new HarmonyMethod(typeof(Regression),"Mp"));fixture.Patch(AccessTools.PropertyGetter(core.GetType("Multiplayer.Client.Multiplayer",true),"InInterface"),new HarmonyMethod(typeof(Regression),"UI"));
 var tm=(TickManager)Empty(typeof(TickManager));AccessTools.Field(typeof(TickManager),"ticksGameInt").SetValue(tm,1000);AccessTools.Field(po.GetType("PerformanceOptimizer.PerformanceOptimizerMod",true),"tickManager").SetValue(null,tm);AccessTools.Field(t,"refreshRateStatic").SetValue(null,60);
 var cache=(IDictionary)AccessTools.Field(t,"cachedResults").GetValue(null);var pawn=(Pawn)Empty(typeof(Pawn));pawn.def=(ThingDef)Empty(typeof(ThingDef));pawn.thingIDNumber=42;var handler=(ThoughtHandler)Empty(typeof(ThoughtHandler));handler.pawn=pawn;var target=AccessTools.Method(typeof(ThoughtHandler),"TotalMoodOffset");
 fixture.Patch(target,transpiler:new HarmonyMethod(typeof(Regression),"FakeThoughtBody"));
 var original=new Harmony("test.actual.optimizer");original.Patch(target,new HarmonyMethod(prefix){priority=int.MaxValue},new HarmonyMethod(postfix){priority=int.MinValue});var dim=new Harmony("test.other.mod");dim.Patch(target,postfix:new HarmonyMethod(typeof(Regression),"Dim"));
 sun=0.8f;Check(Math.Abs(handler.TotalMoodOffset()-0.4f)<0.00001f&&calls==1,"actual optimizer pipeline caches other-mod adjusted mood");sun=0.2f;Check(Math.Abs(handler.TotalMoodOffset()-0.4f)<0.00001f&&calls==1,"actual cache reproduces stale mood before fix");
 var h=new Harmony("test.sun.fix");var patch=a.GetType("MenuMultiplayerFix.MoodCachePatch",true);AccessTools.Method(patch,"Install").Invoke(null,new object[]{h});
 mp=true;ui=false;Check(Math.Abs(handler.TotalMoodOffset()-0.1f)<0.00001f&&calls==2,"MP simulation bypasses stale cache in existing patch chain");sun=0.6f;Check(Math.Abs(handler.TotalMoodOffset()-0.3f)<0.00001f&&calls==3,"same-tick simulation recomputes mood and keeps other mod effect");
 var entry=cache[pawn];Check(Math.Abs((float)AccessTools.Field(entry.GetType(),"cachedValue").GetValue(entry)-0.4f)<0.00001f,"simulation bypass leaves UI cache untouched");
 ui=true;Check(Math.Abs(handler.TotalMoodOffset()-0.4f)<0.00001f&&calls==3,"multiplayer UI retains caching");ui=false;mp=false;Check(Math.Abs(handler.TotalMoodOffset()-0.4f)<0.00001f&&calls==3,"single-player retains caching");
 AccessTools.Field(typeof(TickManager),"ticksGameInt").SetValue(tm,1060);Check(Math.Abs(handler.TotalMoodOffset()-0.3f)<0.00001f&&calls==4,"single-player cache refresh still works");
 cache.Clear();mp=true;sun=0.9f;Check(Math.Abs(handler.TotalMoodOffset()-0.45f)<0.00001f&&cache.Count==0,"MP cold cache needs no state and does not allocate entries");
 Check(Harmony.GetPatchInfo(target).Postfixes.Count==3,"unrelated optimizer and other-mod hook registrations remain");
 // Newly rebuilt Harmony chain must also see the bypass.
 original.UnpatchAll("test.actual.optimizer");original.Patch(target,new HarmonyMethod(prefix){priority=int.MaxValue},new HarmonyMethod(postfix){priority=int.MinValue});sun=0.7f;Check(Math.Abs(handler.TotalMoodOffset()-0.35f)<0.00001f,"rebuilt optimizer chain retains bypass");
 h.UnpatchAll("test.sun.fix");original.UnpatchAll("test.actual.optimizer");dim.UnpatchAll("test.other.mod");TestInstant(patch,fixture);fixture.UnpatchAll("fixture.sun");Console.WriteLine("ALL "+checks+" CHECKS PASSED");
  }
 static void TestInstant(Type patch,Harmony fixture) {
 var need=(Need_Mood)Empty(typeof(Need_Mood));
 var tick=AccessTools.Field(typeof(Need_Mood),"lastInstantMoodCheckTick");var value=AccessTools.Field(typeof(Need_Mood),"lastInstantMood");
 Action<int,float> set=(t,v)=>{tick.SetValue(need,t);value.SetValue(need,v);};
 var before=AccessTools.Method(patch,"BeforeInstantMood");var after=AccessTools.Method(patch,"AfterInstantMood");
 mp=true;ui=true;set(100,0.4f);object[] input={100,0.4f,null};before.Invoke(null,input);
 object[] output={101,0.8f,input[2]};after.Invoke(null,output);
 Check((int)output[0]==100&&(float)output[1]==0.4f,"UI instant-mood cache restored exactly");
 ui=false;input=new object[]{100,0.4f,null};before.Invoke(null,input);output=new object[]{101,0.8f,input[2]};after.Invoke(null,output);
 Check((int)output[0]==101&&(float)output[1]==0.8f,"simulation instant-mood cache updates retained");
 mp=false;ui=true;input=new object[]{100,0.4f,null};before.Invoke(null,input);output=new object[]{101,0.8f,input[2]};after.Invoke(null,output);
 Check((int)output[0]==101&&(float)output[1]==0.8f,"single-player instant-mood cache untouched");
 var instant=AccessTools.PropertyGetter(typeof(Need_Mood),"CurInstantLevel");var hh=new Harmony("test.instant");
 hh.Patch(instant,prefix:new HarmonyMethod(patch,"BeforeInstantMood"),finalizer:new HarmonyMethod(patch,"AfterInstantMood"));
 fixture.Patch(instant,prefix:new HarmonyMethod(typeof(Regression),"FakeInstant"));
 mp=true;ui=true;set(100,0.4f);Check(need.CurInstantLevel==0.8f&&(int)tick.GetValue(need)==100&&(float)value.GetValue(need)==0.4f,"actual getter chain returns UI result while restoring simulation cache");
 throwing=true;try {float ignored=need.CurInstantLevel;throw new Exception("missing error");}catch(InvalidOperationException){}
 Check((int)tick.GetValue(need)==100&&(float)value.GetValue(need)==0.4f,"exception propagates with instant cache restored");throwing=false;
 hh.UnpatchAll("test.instant");
 }
 static bool throwing;
 static bool FakeInstant(ref int ___lastInstantMoodCheckTick,ref float ___lastInstantMood,ref float __result) {
 ___lastInstantMoodCheckTick=101;___lastInstantMood=0.8f;__result=0.8f;
 if(throwing)throw new InvalidOperationException("fixture");return false;
 }
}
