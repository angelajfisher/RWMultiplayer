using System;using System.Linq;using System.Collections.Generic;using System.Reflection;using System.Runtime.Serialization;using HarmonyLib;using Verse;using RimWorld;
class Regression {
 static bool mp,executing,spawned=true;static Map map,current;static int checks;static Bill queued;static bool desired;
 static bool Mp(ref bool __result){__result=mp;return false;}static bool Executing(ref bool __result){__result=executing;return false;}static bool Skip(){return false;}
 static bool Spawned(ref bool __result){__result=spawned;return false;}static bool Map(ref Map __result){__result=map;return false;}static bool Current(ref Map __result){__result=current;return false;}
 static bool Queue(Bill bill,bool suspended){if(mp&&!executing){queued=bill;desired=suspended;return false;}return true;}
 static object Empty(Type t)=>FormatterServices.GetUninitializedObject(t);
 static void Check(bool b,string s){if(!b)throw new Exception(s);checks++;Console.WriteLine("PASS "+s);}
 static void Main(string[] args){
 var asm=Assembly.LoadFrom(args[0]);var api=Assembly.LoadFrom(args[1]);Assembly.LoadFrom(args[2]);var nice=Assembly.LoadFrom(args[3]);var patch=asm.GetType("MenuMultiplayerFix.NiceBillSuspendPatch",true);var type=nice.GetType("NiceBillTab.TabBillsDrawer",true);var original=AccessTools.Method(type,"SuspendBill");AccessTools.Field(patch,"original").SetValue(null,original);
 var fixture=new Harmony("fixture.bills");fixture.Patch(AccessTools.Method(typeof(DefOfHelper),"EnsureInitializedInCtor"),new HarmonyMethod(typeof(Regression),"Skip"));
 fixture.Patch(AccessTools.PropertyGetter(api.GetType("Multiplayer.API.MP"),"IsInMultiplayer"),new HarmonyMethod(typeof(Regression),"Mp"));fixture.Patch(AccessTools.PropertyGetter(api.GetType("Multiplayer.API.MP"),"IsExecutingSyncCommand"),new HarmonyMethod(typeof(Regression),"Executing"));
 fixture.Patch(AccessTools.PropertyGetter(typeof(Thing),"Spawned"),new HarmonyMethod(typeof(Regression),"Spawned"));fixture.Patch(AccessTools.PropertyGetter(typeof(Thing),"Map"),new HarmonyMethod(typeof(Regression),"Map"));fixture.Patch(AccessTools.PropertyGetter(typeof(Find),"CurrentMap"),new HarmonyMethod(typeof(Regression),"Current"));
 var callers=(List<MethodInfo>)AccessTools.Method(patch,"FindCallers").Invoke(null,new object[]{type});int sites=0;
 foreach(var caller in callers){var code=PatchProcessor.GetOriginalInstructions(caller).ToList();sites+=code.Count(i=>i.Calls(original));var rewritten=((IEnumerable<CodeInstruction>)AccessTools.Method(patch,"Transpiler").Invoke(null,new object[]{code})).ToList();Check(!rewritten.Any(i=>i.Calls(original)),"actual UI caller rewritten: "+caller.Name);}
 Check(sites==3,"all three installed custom/classic suspend-resume call sites found");
 bool refused=false;try{AccessTools.Method(patch,"Transpiler").Invoke(null,new object[]{new List<CodeInstruction>()});}catch(TargetInvocationException e){refused=e.InnerException is InvalidOperationException;}Check(refused,"unknown caller IL rejected");
 var h=new Harmony("test.bills");h.Patch(original,prefix:new HarmonyMethod(patch,"BeforeOriginal"));Check(true,"actual setter Harmony pipeline patched; UI callers verified by IL");
 var command=AccessTools.Method(patch,"SetSuspended");Action<Bill,bool> apply=(b,s)=>command.Invoke(null,new object[]{b,s});
 var giver=(Building_WorkTable)Empty(typeof(Building_WorkTable));giver.def=(ThingDef)Empty(typeof(ThingDef));var stack=new BillStack(giver);var bill=(Bill_Production)Empty(typeof(Bill_Production));bill.billStack=stack;stack.Bills.Add(bill);map=current=(Map)Empty(typeof(Map));
 mp=false;apply(bill,true);Check(bill.suspended,"single-player explicit suspend works");apply(bill,false);Check(!bill.suspended,"single-player resume works");
 mp=true;executing=false;apply(bill,true);Check(!bill.suspended,"unguarded multiplayer UI invocation cannot write locally");
 fixture.Patch(command,prefix:new HarmonyMethod(typeof(Regression),"Queue"));original.Invoke(null,new object[]{bill,true});Check(!bill.suspended&&queued==bill&&desired,"original setter redirects to synchronized request without local mutation");
 executing=true;apply(queued,desired);Check(bill.suspended,"replayed suspend applies to selected bill");apply(queued,desired);Check(bill.suspended,"duplicate explicit suspend is idempotent");apply(bill,false);Check(!bill.suspended,"replayed resume applies");
 current=(Map)Empty(typeof(Map));apply(bill,true);Check(!bill.suspended,"wrong-map command rejected");current=map;
 bill.deleted=true;apply(bill,true);Check(!bill.suspended,"deleted bill rejected");bill.deleted=false;
 stack.Bills.Remove(bill);apply(bill,true);Check(!bill.suspended,"removed bill rejected");stack.Bills.Add(bill);
 spawned=false;apply(bill,true);Check(!bill.suspended,"despawned workbench rejected");spawned=true;
 apply(null,true);Check(true,"missing bill safely ignored");
 h.UnpatchAll("test.bills");fixture.UnpatchAll("fixture.bills");Console.WriteLine("ALL "+checks+" CHECKS PASSED");
 }
}
