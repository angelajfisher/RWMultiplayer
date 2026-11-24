using System;
using System.Collections.Generic;
using HarmonyLib;
using Multiplayer.Client;
using RimWorld;
using Verse;
using MP = Multiplayer.Client.Multiplayer;

namespace MultiplayerQuestFactionFix;

public sealed class DismissedQuestOffers : IExposable
{
    public int worldId, factionId;
    public HashSet<int> quests = new();
    public void ExposeData()
    {
        Scribe_Values.Look(ref worldId,"worldId"); Scribe_Values.Look(ref factionId,"factionId");
        Scribe_Collections.Look(ref quests,"quests",LookMode.Value); quests ??= new();
    }
}

// Local UI preferences, never game-component or synchronized simulation state.
// Logical quest IDs survive host snapshots whose notification letter IDs differ.
public sealed class QuestNotificationSettings : ModSettings
{
    public List<DismissedQuestOffers> entries = new();
    private readonly Dictionary<(int,int),DismissedQuestOffers> index = new();
    public bool Contains(int world,int faction,int quest) => index.TryGetValue((world,faction),out var entry) && entry.quests.Contains(quest);
    public bool Record(int world,int faction,int quest)
    {
        if (!index.TryGetValue((world,faction),out var entry))
        {
            entry = new DismissedQuestOffers { worldId=world,factionId=faction };
            entries.Add(entry); index.Add((world,faction),entry);
        }
        return entry.quests.Add(quest);
    }
    public override void ExposeData()
    {
        Scribe_Collections.Look(ref entries,"dismissedQuestOfferIcons",LookMode.Deep); entries ??= new();
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            index.Clear();
            foreach (var entry in entries) index[(entry.worldId,entry.factionId)] = entry;
        }
    }
}

public static class QuestOfferNotices
{
    private static QuestNotificationSettings settings;
    private static Action save;
    public static void Configure(QuestNotificationSettings value,Action write) { settings=value; save=write; }
    public static bool IsObsolete(Quest quest) => quest != null &&
        (quest.dismissed || quest.Historical || (!quest.initiallyAccepted && quest.EverAccepted));
    public static bool IsDismissed(Quest quest,Faction viewer)
    {
        var info=Find.World?.info;
        return quest != null && viewer != null && info != null && settings?.Contains(info.persistentRandomValue,viewer.loadID,quest.id)==true;
    }
    public static void Remember(Letter letter)
    {
        if (!QuestOwnership.Enabled || !MP.InInterface || TickPatch.Simulating || letter is not NewQuestLetter notice) return;
        if (Record(notice,MP.RealPlayerFaction)) Persist();
    }
    private static bool Record(NewQuestLetter notice,Faction viewer)
    {
        var info=Find.World?.info;
        return notice.quest != null && QuestOwnership.IsColonyFaction(viewer) && info != null && settings != null &&
            settings.Record(info.persistentRandomValue,viewer.loadID,notice.quest.id);
    }
    public static int DismissCurrent()
    {
        if (!QuestOwnership.Enabled || !MP.InInterface || TickPatch.Simulating || Find.LetterStack==null) return 0;
        int count=0; var viewer=MP.RealPlayerFaction;
        foreach (var letter in Find.LetterStack.LettersListForReading)
            if (letter is NewQuestLetter notice && ActionableLetters.VisibleToViewer(notice) && Record(notice,viewer)) count++;
        if (count>0) Persist(); return count;
    }
    private static void Persist()
    {
        try { save?.Invoke(); }
        catch(Exception e) { Log.Warning("[MP Quest Faction Fix] Could not save local notification dismissals: "+e.Message); }
    }
}

[HarmonyPatch(typeof(LetterStack),nameof(LetterStack.RemoveLetter))]
static class RememberDismissedQuestOffer
{
    static void Prefix(LetterStack __instance,Letter let)
    {
        if (let is NewQuestLetter && __instance.LettersListForReading.Contains(let)) QuestOfferNotices.Remember(let);
    }
}
