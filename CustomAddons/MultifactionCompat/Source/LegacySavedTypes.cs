using System.Collections.Generic;
using Verse;

// These types keep their original namespace on purpose. RimWorld writes the full type name into the
// save (PendingOfferRecovery, a game component) and into the mod's config file
// (QuestNotificationSettings), and resolves it by name when loading. Moving them to
// MultifactionCompat would make every existing save and config fail to find them.
// Do not rename or move this namespace.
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
