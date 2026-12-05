using HarmonyLib;
using Verse;
using UnityEngine;

namespace MultiplayerQuestFactionFix;

public sealed class QuestFactionFixMod : Mod
{
	public const string HarmonyId = "angelajfisher.multiplayerquestfactionfix";

	public QuestFactionFixMod(ModContentPack content)
		: base(content)
	{
        QuestOfferNotices.Configure(GetSettings<QuestNotificationSettings>(),WriteSettings);
		ApplyPatches();
		Log.Message("[MP Quest Faction Fix] v0.3.12 loaded: diplomatic marriage shared-offer integration targets Desynctegrator.");
	}

    public override string SettingsCategory() => "Multiplayer Quest Faction Fix";
    public override void DoSettingsWindowContents(Rect rect)
    {
        var listing=new Listing_Standard(); listing.Begin(rect);
        listing.Label("Quest-offer icons dismissed here stay hidden after reconnecting. Quests remain available in the quest tab and history.");
        if (listing.ButtonText("Dismiss current quest-offer icons")) QuestOfferNotices.DismissCurrent();
        listing.End();
    }

	public static void ApplyPatches()
	{
		new Harmony(HarmonyId).PatchAll(typeof(QuestFactionFixMod).Assembly);
	}
}
