using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using MultiplayerQuestFactionFix;
using RimWorld;
using RimWorld.Planet;
using Verse;
using MP = Multiplayer.Client.Multiplayer;

static partial class Program
{
    sealed class TestDelay : QuestPartActivable
    {
        public AlertReport report;
        public override AlertReport AlertReport => report;
        public override string AlertLabel => "Shuttle arriving";
        public override string AlertExplanation => "Fixture";
    }
    static void TestTradeAndSidebar(Faction colony,Faction other,Faction spectator)
    {
        var seller=Empty<Settlement>(); Set(seller,"factionInt",other); seller.def=new WorldObjectDef {canBePlayerHome=true};
        var q=new Quest {id=447};
        Set(q,"parts",new List<QuestPart>{new QuestPart_JoinPlayer {mapParent=seller}});
        QuestOwnerMemory.Remember(q);
        Check(QuestOwnerMemory.Owner(q)==other,"fixture reproduces previously remembered erroneous requester ownership");
        var trade=new QuestPart_InitiateTradeRequest {settlement=seller};Set(trade,"quest",q);
        Set(q,"parts",new List<QuestPart>{trade});
        Check(QuestOwnership.Owner(q)==null,"trade request settlement is not treated as quest owner even with stale saved memory");
        Check(QuestOwnership.ShouldShow(q,colony)&&QuestOwnership.ShouldShow(q,other),"settlement supply request is visible to both player factions");
        Check(QuestLetterRouting.Recipients(new StandardLetter {quest=q}).Count==2,"public supply-request outcomes route to both colonies");
        var canAccept=AccessTools.Method(typeof(QuestOwnership).Assembly.GetType("MultiplayerQuestFactionFix.QuestAcceptancePatch"),"CanAccept");
        Check((bool)canAccept.Invoke(null,new object[]{q,colony})&&(bool)canAccept.Invoke(null,new object[]{q,other}),"either colony can accept the public settlement request");
        var map=MakeTarget(colony);
        Set(q,"parts",new List<QuestPart>{trade,new QuestPart_JoinPlayer {mapParent=map}});
        Check(QuestOwnership.Owner(q)==colony,"explicit colony recruitment target still takes precedence over trade requester");
        Set(q,"parts",new List<QuestPart>()); q.root=new QuestScriptDef { defName="TradeRequest" };
        Check(QuestOwnership.Owner(q)==null && QuestOwnership.ShouldShow(q,colony),"cleaned trade request ignores erroneous historical owner memory");
        q.root=null;
        var privateQuest=new Quest {id=448};Set(privateQuest,"parts",new List<QuestPart>{new QuestPart_JoinPlayer {mapParent=map}});
        var delay=new TestDelay {quest=privateQuest,report=AlertReport.Active};
        MP.game.myFactionLoading=other;
        var getter=AccessTools.PropertyGetter(typeof(QuestPartActivable),"CachedAlert");
        var alert=(Alert)getter.Invoke(delay,null);
        Check(alert!=null&&!alert.GetReport().active,"quest countdown alert is inactive for a foreign colony even without a culprit");
        MP.game.myFactionLoading=colony;var same=(Alert)getter.Invoke(delay,null);
        Check(ReferenceEquals(alert,same)&&same.GetReport().active,"the owner sees the countdown and the local cached alert recovers after faction switch");
        MP.game.myFactionLoading=spectator;same=(Alert)getter.Invoke(delay,null);
        Check(!same.GetReport().active,"spectators do not see a private colony countdown");
        Set(q,"parts",new List<QuestPart>{trade}); var publicDelay=new TestDelay {quest=q,report=AlertReport.Active};
        MP.game.myFactionLoading=other; Check(((Alert)getter.Invoke(publicDelay,null)).GetReport().active,"public world countdown with no colony target remains visible");
        MP.game.myFactionLoading=colony;
    }
}
