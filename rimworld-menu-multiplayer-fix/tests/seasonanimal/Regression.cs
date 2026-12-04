using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using Verse;

class Regression {
 static bool mp; static int messages,checks;
 static bool Mp(ref bool __result){__result=mp;return false;}
 static bool CountMessage(){messages++;return false;}
 static bool SkipLog()=>false;
 static void Check(bool ok,string name){if(!ok)throw new Exception(name);checks++;Console.WriteLine("PASS "+name);}
 static void Main(string[] args){
  var own=Assembly.LoadFrom(args[0]);var api=Assembly.LoadFrom(args[1]);var animals=Assembly.LoadFrom(args[2]);
  var fixture=new Harmony("fixture.seasonanimal");
  fixture.Patch(AccessTools.Method(typeof(Log),"Message",new[]{typeof(string)}),prefix:new HarmonyMethod(typeof(Regression),nameof(SkipLog)));
  fixture.Patch(AccessTools.PropertyGetter(api.GetType("Multiplayer.API.MP",true),"IsInMultiplayer"),prefix:new HarmonyMethod(typeof(Regression),nameof(Mp)));
  var season=own.GetType("MenuMultiplayerFix.SeasonNotificationPatch",true);
  var seasonTarget=AccessTools.DeclaredMethod(typeof(DateNotifier),"DateNotifierTick");
  var seasonHook=AccessTools.Method(season,"Transpiler");
  var source=AccessTools.Field(season,"OriginalMessage").GetValue(null);
  var replacement=AccessTools.Field(season,"Replacement").GetValue(null);
  var before=PatchProcessor.GetOriginalInstructions(seasonTarget);
  var after=((IEnumerable<CodeInstruction>)seasonHook.Invoke(null,new object[]{before})).ToList();
  Check(after.Count(c=>Equals(c.operand,replacement))==1&&!after.Any(c=>Equals(c.operand,source)),"season message call replaced exactly once");
  AccessTools.Method(season,"Install").Invoke(null,new object[]{new Harmony("test.season")});
  Check(Harmony.GetPatchInfo(seasonTarget)!=null,"season transpiler installs on actual game method");
  fixture.Patch((MethodInfo)source,prefix:new HarmonyMethod(typeof(Regression),nameof(CountMessage)));
  var show=AccessTools.Method(season,"ShowSeasonMessage");
  mp=true;show.Invoke(null,new object[]{"Summer",null,true});Check(messages==0,"multiplayer season message allocates no ID");
  mp=false;show.Invoke(null,new object[]{"Summer",null,true});Check(messages==1,"single-player season message forwarded");
  var animal=own.GetType("MenuMultiplayerFix.AnimalPlayNullPatch",true);
  var animalType=animals.GetType("AnimalsLogic.Recreation.JobDriver_PlayWithAnimal",true);
  var animalTarget=AccessTools.DeclaredMethod(animalType,"<MakeNewToils>b__9_3");
  var animalHook=AccessTools.Method(animal,"Transpiler");
  var amended=((IEnumerable<CodeInstruction>)animalHook.Invoke(null,new object[]{PatchProcessor.GetOriginalInstructions(animalTarget)})).ToList();
  Check(amended.Count(c=>Equals(c.operand,AccessTools.Method(animal,"SafePosition")))==1&&amended.Count(c=>Equals(c.operand,AccessTools.Method(animal,"SafeMap")))==1&&amended.Count(c=>Equals(c.operand,AccessTools.Method(animal,"SafeIcon")))==1,"animal heart effect guards all three calls");
  AccessTools.Method(animal,"Install").Invoke(null,new object[]{new Harmony("test.animal")});
  var animalPatches=Harmony.GetPatchInfo(animalTarget);
  Check(animalPatches!=null&&animalPatches.Prefixes.Count>0&&animalPatches.Transpilers.Count>0,"animal guard and transpiler install on actual mod method");
  var pos=(IntVec3)AccessTools.Method(animal,"SafePosition").Invoke(null,new object[]{null});
  var map=AccessTools.Method(animal,"SafeMap").Invoke(null,new object[]{null});
  AccessTools.Method(animal,"SafeIcon").Invoke(null,new object[]{pos,map,null,.42f});
  Check(!pos.IsValid&&map==null,"missing animal skips cosmetic heart without exception");
  Check(!(bool)AccessTools.Method(animal,"BeforeTick").Invoke(null,new object[]{null}),"missing job skips animal tick action");
  var graphic=own.GetType("MenuMultiplayerFix.GraphicRandomPatch",true);
  var graphicGetter=AccessTools.PropertyGetter(typeof(Graphic_Random),"MatSingle");
  AccessTools.Method(graphic,"Install").Invoke(null,new object[]{new Harmony("test.graphicrandom")});
  var graphicPatches=Harmony.GetPatchInfo(graphicGetter);
  Check(graphicPatches!=null&&graphicPatches.Prefixes.Count>0&&graphicPatches.Finalizers.Count>0,"random graphic getter scoped on actual game method");
  mp=true;Rand.PushState();int expected=Rand.Int;Rand.PopState();
  object[] state={false};AccessTools.Method(graphic,"Before").Invoke(null,state);int inner=Rand.Int;
  AccessTools.Method(graphic,"After").Invoke(null,state);int actual=Rand.Int;
  Check(inner==expected&&actual==expected,"cosmetic graphic RNG is restored after multiplayer lookup");
  Console.WriteLine("ALL "+checks+" CHECKS PASSED");
 }
}
