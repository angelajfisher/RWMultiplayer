using System;
using System.IO;
using HarmonyLib;
using Multiplayer.Client;
using MultifactionCompat;
using RimWorld;
using RimWorld.Planet;
using MultiplayerQuestFactionFix;
using Verse;
using MP = Multiplayer.Client.Multiplayer;

static partial class Program
{
    static void TestRejoinNotifications(Faction colony,Faction other,Faction spectator)
    {
        var patch=new Harmony("quest-fix.smoke.rejoin");
        patch.Patch(AccessTools.PropertyGetter(typeof(MP),nameof(MP.InInterface)),prefix:new HarmonyMethod(typeof(Program),nameof(InterfaceMode)));
        patch.Patch(AccessTools.Method(typeof(GenTypes),nameof(GenTypes.GetTypeInAnyAssembly)),prefix:new HarmonyMethod(typeof(Program),nameof(NotificationFixtureType)));
        var info=Empty<WorldInfo>(); info.persistentRandomValue=1848; Set(Find.World,"info",info);
        MP.game.myFactionLoading=colony;
        var ledger=new QuestNotificationSettings(); int writes=0; QuestOfferNotices.Configure(ledger,()=>writes++);
        var oldQuest=new Quest { id=40001 }; Set(oldQuest,"ended",true);
        var oldOffer=new NewQuestLetter { quest=oldQuest,ID=14001 };
        Check(!ActionableLetters.VisibleToViewer(oldOffer),"historical Terror Pods-style quest-offer icon is hidden for colony players");
        Check(ActionableLetters.VisibleToViewer(new StandardLetter { quest=oldQuest }),"obsolete offer filtering does not suppress the quest's separate outcome notification");
        Check(ActionableLetters.VisibleToViewer(new ChoiceLetter_AcceptCreepJoiner { quest=oldQuest }),"offer cleanup does not discard genuine pending decision letters");
        var dismissed=new Quest { id=40002,dismissed=true };
        Check(!ActionableLetters.VisibleToViewer(new NewQuestLetter {quest=dismissed}),"dismissed quest-offer icons are hidden without dismissing any additional quests");
        var accepted=new Quest { id=40003,acceptanceTick=1 };
        Check(!ActionableLetters.VisibleToViewer(new NewQuestLetter {quest=accepted}),"an already accepted quest no longer repeats its original available-offer icon");
        accepted.initiallyAccepted=true;
        Check(ActionableLetters.VisibleToViewer(new NewQuestLetter {quest=accepted}),"new automatically active quest notifications remain visible");
        var live=new Quest { id=40004,name="Mechanoid Transport" };
        var original=new NewQuestLetter { quest=live,ID=14004 };
        Check(ActionableLetters.VisibleToViewer(original),"still-active Mechanoid Transport offer remains visible until the local player dismisses it");
        var stack=new LetterStack(); Set(Current.Game,"letterStack",stack); stack.LettersListForReading.Add(original);
        interfaceMode=true; stack.RemoveLetter(original); interfaceMode=false;
        Check(writes==1 && QuestOfferNotices.IsDismissed(live,colony),"real local removal records and persists the logical offer dismissal once");
        var restored=new NewQuestLetter {quest=live,ID=99999}; stack.LettersListForReading.Add(restored);
        Check(!ActionableLetters.VisibleToViewer(restored),"host snapshot with a different letter ID cannot resurrect a dismissed offer on rejoin");
        Check(!live.dismissed && stack.LettersListForReading.Contains(restored),"local icon dismissal leaves the quest and shared snapshot letter intact");
        Check(QuestOwnership.ShouldShow(live,colony),"locally dismissed offer remains available in the quest tab");
        var open=AccessTools.Method(typeof(ActionableLetters).Assembly.GetType("MultifactionCompat.QuestOfferOpenPatch"),"Prefix");
        Check((bool)open.Invoke(null,new object[]{restored}),"manual archive inspection can still open a locally dismissed quest offer");
        MP.game.myFactionLoading=other; Check(ActionableLetters.VisibleToViewer(restored),"one colony's local dismissal does not hide another colony's offer");
        MP.game.myFactionLoading=colony; info.persistentRandomValue=1948;
        Check(ActionableLetters.VisibleToViewer(restored),"identical quest IDs in another world are unaffected"); info.persistentRandomValue=1848;
        var live2=new Quest {id=40005}; var simulationLetter=new NewQuestLetter {quest=live2,ID=14005};stack.LettersListForReading.Add(simulationLetter);
        interfaceMode=false; stack.RemoveLetter(simulationLetter);
        Check(!QuestOfferNotices.IsDismissed(live2,colony) && writes==1,"simulation-side removal cannot modify local dismissal preferences");
        stack.LettersListForReading.Add(simulationLetter);
        interfaceMode=true; int count=QuestOfferNotices.DismissCurrent(); interfaceMode=false;
        Check(count==1 && writes==2 && !ActionableLetters.VisibleToViewer(simulationLetter),"one-click backlog dismissal hides only eligible offer icons and writes settings once");
        string path=Path.Combine(Path.GetTempPath(),"quest-notice-settings-"+Guid.NewGuid()+".xml");
        Scribe.saver.InitSaving(path,"settings");ledger.ExposeData();Scribe.saver.FinalizeSaving();
        var loaded=new QuestNotificationSettings();Scribe.loader.InitLoading(path);loaded.ExposeData();
        Scribe.loader.crossRefs.RegisterForCrossRefResolve(loaded); Scribe.loader.initer.RegisterForPostLoadInit(loaded);
        Scribe.loader.crossRefs.ResolveAllCrossReferences();Scribe.loader.initer.DoAllPostLoadInits();Scribe.loader.ForceStop();File.Delete(path);
        QuestOfferNotices.Configure(loaded,null);
        Check(!ActionableLetters.VisibleToViewer(restored),"local dismissal survives actual settings serialization and a simulated application restart");
        Check(loaded.Contains(1848,colony.loadID,live.id) && !loaded.Contains(1848,other.loadID,live.id),"saved dismissal settings preserve world and faction separation");
        patch.UnpatchAll(patch.Id);QuestOfferNotices.Configure(new QuestNotificationSettings(),null);
        MP.game.myFactionLoading=colony;
    }
    static bool NotificationFixtureType(string __0,ref Type __result)
    {
        var type=typeof(QuestNotificationSettings).Assembly.GetType(__0,false);
        if(type==null)return true;__result=type;return false;
    }
}
