using System;
using System.Collections.Generic;
using System.Reflection;
using MenuMultiplayerFix;
using Verse;
using RimWorld;
namespace HarmonyLib {
 public class HarmonyMethod { public HarmonyMethod(Type t,string n) {} }
 public class Harmony { public void Patch(MethodInfo m,HarmonyMethod prefix) {} }
 public static class AccessTools {
  public static Type TypeByName(string n)=>typeof(Program).Assembly.GetType(n);
  public static FieldInfo Field(Type t,string n)=>t.GetField(n,BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static);
  public static MethodInfo DeclaredMethod(Type t,string n,Type[] p)=>t.GetMethod(n,BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static,null,p,null);
 }
}
namespace Multiplayer.API {
 public enum SyncContext { CurrentMap }
 public class Registration { public Registration SetContext(SyncContext c)=>this; }
 public static class MP { public static bool IsInMultiplayer=true, IsExecutingSyncCommand=true; public static Registration RegisterSyncMethod(Type t,string n)=>new(); }
}
namespace UnityEngine { public struct Rect {} public enum Color { white,gray } public static class GUI { public static Color color=Color.white; public static bool enabled=true; } }
namespace Verse {
 public class Letter {}
 public class Window { public bool closed; public void Close()=>closed=true; }
 public class SimpleCurve { public float Evaluate(float value)=>value/10; }
 public class Pawn { public float MarketValue=1000; public bool Dead,Destroyed,lodger; public Relations relations=new(); public Faction Faction=new(); }
 public class Relations { public float chance=1; public int added; public float SecondaryLovinChanceFactor(Pawn p)=>chance; public void AddDirectRelation(object d,Pawn p)=>added++; }
 public static class PawnsFinder { public static List<Pawn> AllMaps_FreeColonistsSpawned=new(); }
 public class Letters { public List<Letter> LettersListForReading=new(); public void RemoveLetter(Letter l)=>LettersListForReading.Remove(l); }
 public class Signals { public List<Signal> sent=new(); public void SendSignal(Signal s)=>sent.Add(s); }
 public struct Signal { public string tag; public object arg; public Signal(string t,object a=null) {tag=t;arg=a;} }
 public static class Find { public static Letters LetterStack=new(); public static Signals SignalManager=new(); }
 public static class Messages { public static string last; public static void Message(string s,object t,bool b=true) {last=s;} }
 public static class Log { public static void Message(string s) {} }
 public static class Extensions { public static object Named(this object o,string n)=>o; public static string Translate(this string s,params object[] p)=>s; }
 public static class Widgets { public static Queue<bool> clicks=new(); public static bool ButtonText(UnityEngine.Rect r,string s,bool active=true)=>clicks.Count>0 && clicks.Dequeue() && active; }
}
namespace RimWorld {
 public class Quest { public int id; public bool Historical; }
 public enum TechLevel { Medieval=3,Industrial=4 }
 public class FactionDef { public TechLevel techLevel=TechLevel.Industrial; }
 public class Faction { public FactionDef def=new(); }
 public static class PawnRelationDefOf { public static object Fiance=new(); }
 public static class QuestUtility { public static bool IsQuestLodger(Pawn p)=>p.lodger; }
 public static class MessageTypeDefOf { public static object RejectInput=new(),PositiveEvent=new(); }
}
namespace RomanceOnTheRim {
 public class DialogLetter_DiplomaticMarriage:Letter { public Quest quest; public Pawn suitor; public string acceptSignal="accept",rejectSignal="reject"; public bool isAway; }
 public static class QuestUtils { public static readonly SimpleCurve GoodWillMarketValueCurve=new(); }
 public class Dialog_DiplomaticMarriage:Window { public static string tooltip; public static void ShowTooltipInMiddle(string s,UnityEngine.Rect a,UnityEngine.Rect b) {tooltip=s;} public Letter letter; public Pawn betrothed; public bool AcceptButtonActive()=>betrothed!=null; public void AddRejectAndAcceptButtons(UnityEngine.Rect a,UnityEngine.Rect b) {} }
}
namespace MultiplayerQuestFactionFix { public static class DiplomaticMarriageOffers { public static bool available=true; public static Letter Resolve(int id)=>available ? new Letter() : null; } }
class Program {
 static int checks; static void Check(bool b,string s) {if(!b)throw new Exception(s);checks++;}
 static RomanceOnTheRim.DialogLetter_DiplomaticMarriage Offer(Pawn p) {
  Find.LetterStack.LettersListForReading.Clear();Find.SignalManager.sent.Clear();PawnsFinder.AllMaps_FreeColonistsSpawned.Clear();PawnsFinder.AllMaps_FreeColonistsSpawned.Add(p);
  var l=new RomanceOnTheRim.DialogLetter_DiplomaticMarriage{quest=new Quest{id=294},suitor=new Pawn()};Find.LetterStack.LettersListForReading.Add(l);return l;
 }
 static void Main() {
  DiplomaticMarriagePatch.Install(new HarmonyLib.Harmony());
  var p=new Pawn();var l=Offer(p);
  DiplomaticMarriagePatch.Decide(294,p,true);
  Check(l.suitor.relations.added==1 && Find.SignalManager.sent.Count==1 && ReferenceEquals(Find.SignalManager.sent[0].arg,p),"accept selection");
  DiplomaticMarriagePatch.Decide(294,p,true);DiplomaticMarriagePatch.Decide(294,null,false);
  Check(Find.SignalManager.sent.Count==1,"duplicate and conflicting decision");
  l=Offer(p);DiplomaticMarriagePatch.Decide(294,null,false);
  Check(Find.SignalManager.sent[0].tag=="reject" && l.suitor.relations.added==0,"reject");
  DiplomaticMarriagePatch.Decide(294,p,true);Check(Find.SignalManager.sent.Count==1,"accept after rejection");
  l=Offer(p);l.quest.Historical=true;DiplomaticMarriagePatch.Decide(294,p,true);Check(Find.SignalManager.sent.Count==0,"ended quest");
  l=Offer(p);p.Dead=true;DiplomaticMarriagePatch.Decide(294,p,true);Check(Find.SignalManager.sent.Count==0 && Find.LetterStack.LettersListForReading.Count==1,"dead partner leaves offer");p.Dead=false;
  p.lodger=true;DiplomaticMarriagePatch.Decide(294,p,true);Check(Find.SignalManager.sent.Count==0,"lodger");p.lodger=false;
  p.relations.chance=0;DiplomaticMarriagePatch.Decide(294,p,true);Check(Find.SignalManager.sent.Count==0,"ineligible pairing");p.relations.chance=1;
  DiplomaticMarriagePatch.Decide(295,p,true);Check(Find.SignalManager.sent.Count==0,"wrong quest");
  Multiplayer.API.MP.IsExecutingSyncCommand=false;DiplomaticMarriagePatch.Decide(294,p,true);Check(Find.SignalManager.sent.Count==0,"no local execution");
  Multiplayer.API.MP.IsInMultiplayer=false;
  Check(DiplomaticMarriagePatch.Buttons(new RomanceOnTheRim.Dialog_DiplomaticMarriage(),new(),new()),"singleplayer original");
  Multiplayer.API.MP.IsInMultiplayer=true;Multiplayer.API.MP.IsExecutingSyncCommand=true;
  l=Offer(p);l.isAway=true;DiplomaticMarriagePatch.Decide(294,p,true);Check(Find.SignalManager.sent.Count==1,"away quest acceptance");
  l=Offer(p);Find.LetterStack.RemoveLetter(l);DiplomaticMarriagePatch.Decide(294,p,true);Check(Find.SignalManager.sent.Count==0,"expired or removed letter");
  l=Offer(p);l.isAway=true;var dialog=new RomanceOnTheRim.Dialog_DiplomaticMarriage{letter=l,betrothed=p};
  Widgets.clicks.Enqueue(false);Widgets.clicks.Enqueue(false);DiplomaticMarriagePatch.Buttons(dialog,new(),new());
  Check(RomanceOnTheRim.Dialog_DiplomaticMarriage.tooltip=="RotR_DiplomaticMarriageAway_ExpectedGoodWill","away goodwill explanation restored");
  MultiplayerQuestFactionFix.DiplomaticMarriageOffers.available=false;
  Widgets.clicks.Enqueue(false);Widgets.clicks.Enqueue(true);DiplomaticMarriagePatch.Buttons(dialog,new(),new());
  Check(!dialog.closed && Find.SignalManager.sent.Count==0 && Messages.last.Contains("cannot find"),"quest-mod veto retains dialog and explains failure");
  MultiplayerQuestFactionFix.DiplomaticMarriageOffers.available=true;
  Widgets.clicks.Enqueue(false);Widgets.clicks.Enqueue(true);DiplomaticMarriagePatch.Buttons(dialog,new(),new());
  Check(dialog.closed && Find.SignalManager.sent.Count==1,"available offer submits normally");
  l=Offer(p);dialog=new RomanceOnTheRim.Dialog_DiplomaticMarriage{letter=l};
  Widgets.clicks.Enqueue(false);Widgets.clicks.Enqueue(true);DiplomaticMarriagePatch.Buttons(dialog,new(),new());
  Check(!dialog.closed && Find.SignalManager.sent.Count==0,"no selection cannot accept or close dialog");
  Check(RomanceOnTheRim.Dialog_DiplomaticMarriage.tooltip.Contains("Select a pawn"),"no selection is explained");
  Check(UnityEngine.GUI.enabled && UnityEngine.GUI.color==UnityEngine.Color.white,"GUI state restored");
  Console.WriteLine($"{checks} diplomatic marriage regression checks passed (engine/API doubles).");
 }
}
