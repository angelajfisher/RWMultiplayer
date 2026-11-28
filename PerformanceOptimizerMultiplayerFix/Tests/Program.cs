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
 static void Main(string[] args)
 {
  Assembly.LoadFrom(args[0]);
  var h=new Harmony("po.role.fixture");
  foreach(string name in new[]{"Message","Warning","Error"}) h.Patch(AccessTools.Method(typeof(Log),name,new[]{typeof(string)}),prefix:new HarmonyMethod(typeof(Program),nameof(LogMessage)));
  MP.game=Empty<MultiplayerGame>(); MP.game.gameComp=new MultiplayerGameComp{multifaction=true}; MP.session=Empty<MultiplayerSession>(); MP.session.client=new Wire();
  var poMod=AccessTools.TypeByName("PerformanceOptimizer.PerformanceOptimizerMod");
  var tm=Empty<TickManager>();AccessTools.Field(poMod,"tickManager").SetValue(null,tm);
  var single=AccessTools.TypeByName("PerformanceOptimizer.Optimization_Precept_RoleSingle_RecacheActivity");
  var multi=AccessTools.TypeByName("PerformanceOptimizer.Optimization_Precept_RoleMulti_RecacheActivity");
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
