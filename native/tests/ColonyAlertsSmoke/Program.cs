using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using HarmonyLib;
using Multiplayer.Client;
using Multiplayer.Client.Comp;
using Multiplayer.Client.Util;
using Multiplayer.Common;
using Multiplayer.Common.Networking.Packet;
using RimWorld;
using RimWorld.Planet;
using Verse;
using MP=Multiplayer.Client.Multiplayer;

static class Program
{
 static int checks;
 static T Empty<T>() => (T)FormatterServices.GetUninitializedObject(typeof(T));
 static void Set(object o,string name,object value) => AccessTools.Field(o.GetType(),name).SetValue(o,value);
 static void Check(bool ok,string text) {if(!ok)throw new Exception(text);checks++;Console.WriteLine("PASS: "+text);}
 static Faction F(int id) {var f=Empty<Faction>();f.def=new FactionDef {isPlayer=true};Set(f,"loadID",id);return f;}
 static Pawn P(Faction f,Faction host=null) {var p=Empty<Pawn>();Set(p,"factionInt",f);Set(p,"mapIndexOrState",(sbyte)-1);if(host!=null){p.guest=Empty<Pawn_GuestTracker>();Set(p.guest,"pawn",p);Set(p.guest,"hostFactionInt",host);}return p;}
 static Map Map(Faction f) {var parent=Empty<Settlement>();Set(parent,"factionInt",f);parent.def=new WorldObjectDef {canBePlayerHome=true};var m=Empty<Map>();m.info=new MapInfo {parent=parent};return m;}
 static void Main()
 {
  Check(VersionChecker.IsNewer("ahead",1),"strict descendant release is newer");
  foreach(var status in new[]{"identical","behind","diverged",null})Check(!VersionChecker.IsNewer(status,1),"unknown, equal, old and diverged ancestry are not claimed newer: "+status);
  Check(!VersionChecker.IsNewer("ahead",0),"zero ahead commits does not prompt");
  var a=F(20);var b=F(22);var spectator=F(21);var ga=Empty<Game>();var world=Empty<World>();var fm=Empty<FactionManager>();Set(fm,"ofPlayer",a);Set(fm,"allFactions",new List<Faction>{a,b,spectator});Set(world,"factionManager",fm);Set(ga,"worldInt",world);Current.Game=ga;
  MP.game=Empty<MultiplayerGame>();MP.game.worldComp=Empty<MultiplayerWorldComp>();MP.game.worldComp.spectatorFaction=spectator;MP.game.gameComp=new MultiplayerGameComp{multifaction=true};MP.game.myFactionLoading=a;MP.session=Empty<MultiplayerSession>();MP.session.client=new Wire();
  var helper=typeof(MP).Assembly.GetType("Multiplayer.Client.Alerts.ColonyEmergencyAlerts");var mapCheck=AccessTools.Method(helper,"IsMapOurs");var pawnCheck=AccessTools.Method(helper,"IsOurs");
  var own=Map(a);var foreign=Map(b);var pa=P(a);var pb=P(b);var captive=P(b,a);
  Check((bool)mapCheck.Invoke(null,new object[]{own,a})&&!(bool)mapCheck.Invoke(null,new object[]{foreign,a}),"fire map ownership excludes another colony");
  Check((bool)pawnCheck.Invoke(null,new object[]{pa,a})&&!(bool)pawnCheck.Invoke(null,new object[]{pb,a}),"medical alert uses the patient's faction");
  Check((bool)pawnCheck.Invoke(null,new object[]{captive,a}),"prisoners hosted by the colony are included");
  Check(!(bool)pawnCheck.Invoke(null,new object[]{pa,spectator}),"spectators receive no colony emergency alerts");
  var patch=new Harmony("alerts.smoke");var medical=typeof(MP).Assembly.GetType("Multiplayer.Client.Alerts.ColonyMedicalAlert");
  var getter=AccessTools.PropertyGetter(typeof(Alert_LifeThreateningHediff),"SickPawns");patch.Patch(getter,prefix:new HarmonyMethod(typeof(Program),nameof(Stub)),postfix:new HarmonyMethod(AccessTools.Method(medical,"Postfix")));
  fixture=new List<Pawn>{pa,pb,captive};var alert=Empty<Alert_LifeThreateningHediff>();
  var visible=(List<Pawn>)getter.Invoke(alert,null);Check(visible.Count==2&&ReferenceEquals(visible[0],pa)&&ReferenceEquals(visible[1],captive),"actual medical getter filters the report and explanation list together");
  MP.game.myFactionLoading=b;fixture=new List<Pawn>{pa,pb,captive};visible=(List<Pawn>)getter.Invoke(alert,null);Check(visible.Count==1&&ReferenceEquals(visible[0],pb),"another viewer receives only their own medical alert");
  MP.game.gameComp.multifaction=false;fixture=new List<Pawn>{pa,pb};visible=(List<Pawn>)getter.Invoke(alert,null);Check(visible.Count==2,"single-faction play preserves original alert results");
  Console.WriteLine("Colony alerts: "+checks+" checks passed");
 }
 static List<Pawn> fixture;
 static bool Stub(ref List<Pawn> __result){__result=fixture;return false;}
 sealed class Wire:ConnectionBase {protected override void SendRaw(byte[] raw,bool reliable=true){}protected override void OnClose(ServerDisconnectPacket? packet){}}
}
