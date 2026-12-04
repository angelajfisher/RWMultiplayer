using System;
using System.Reflection;
using System.Linq;
using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using Verse;
class ActualPatch {
 static bool multiplayer;
 static int received;
 static bool IsMultiplayer(ref bool __result) { __result=multiplayer; return false; }
 static bool CountReceive() { received++; return false; }
 static int Main(string[] args) {
  var own=Assembly.LoadFrom(args[0]);var ta=Assembly.LoadFrom(args[1]);
  var patch=own.GetType("MenuMultiplayerFix.TechAdvancingNotificationPatch",true);
  var original=AccessTools.Method(ta.GetType("TechAdvancing.TA_ResearchManager",true),"Postfix");
  var receive=(MethodInfo)AccessTools.Field(patch,"Receive").GetValue(null);
  var replacement=(MethodInfo)AccessTools.Field(patch,"Replacement").GetValue(null);
  var transpiler=AccessTools.Method(patch,"Transpiler");
  var before=PatchProcessor.GetOriginalInstructions(original);
  var after=((IEnumerable<CodeInstruction>)transpiler.Invoke(null,new object[]{before})).ToList();
  if(after.Count(c=>Equals(c.operand,replacement))!=1 || after.Any(c=>Equals(c.operand,receive)))throw new Exception("replacement failed");
  Console.WriteLine("PASS: actual installed Tech Advancing IL has exactly one notification, replaced successfully");
  foreach(var list in new[]{new List<CodeInstruction>(),new List<CodeInstruction>{new CodeInstruction(OpCodes.Callvirt,receive),new CodeInstruction(OpCodes.Callvirt,receive)}}) {
   bool rejected=false;try{transpiler.Invoke(null,new object[]{list});}catch(TargetInvocationException e){rejected=e.InnerException is InvalidOperationException;}
   if(!rejected)throw new Exception("unexpected IL accepted");
  }
  Console.WriteLine("PASS: missing or duplicate notification calls rejected");
  // Install the production transpiler with Harmony on the game Mono runtime.
  new Harmony("test.research.notification").Patch(original,transpiler:new HarmonyMethod(transpiler));
  Console.WriteLine("PASS: Harmony injection into actual Tech Advancing method on game Mono");
  var api=Assembly.LoadFrom(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(args[0]),"0MultiplayerAPI.dll"));
  var h=new Harmony("test.research.branches");
  h.Patch(AccessTools.PropertyGetter(api.GetType("Multiplayer.API.MP"),"IsInMultiplayer"),prefix:new HarmonyMethod(AccessTools.Method(typeof(ActualPatch),"IsMultiplayer")));
  h.Patch(receive,prefix:new HarmonyMethod(AccessTools.Method(typeof(ActualPatch),"CountReceive")));
  var arguments=new object[]{new LetterStack(),default(TaggedString),default(TaggedString),null,null,0,true};
  multiplayer=true;replacement.Invoke(null,arguments);
  if(received!=0)throw new Exception("multiplayer notification not suppressed");
  multiplayer=false;replacement.Invoke(null,arguments);
  if(received!=1)throw new Exception("singleplayer notification not forwarded");
  Console.WriteLine("PASS: production shim suppresses MP letters and forwards SP letters");
  return 0;
 }
}
