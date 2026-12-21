using System;
using System.IO;
using HarmonyLib;
using MultifactionCompat.UIRethemed;
using MultiplayerQuestFactionFix;
using UnityEngine;
using Verse;

namespace MultifactionCompat;

public sealed class MultifactionCompatMod : Mod
{
	public const string HarmonyId = "angelajfisher.multifactioncompat";

	// This mod used to be "Multiplayer Quest Faction Fix" (folder QuestFactionFix). RimWorld names the
	// settings file after the mod folder and class, so the old file is copied once to the new name.
	private const string OldSettingsFolder = "QuestFactionFix";
	private const string OldSettingsClass = "QuestFactionFixMod";

	public MultifactionCompatMod(ModContentPack content)
		: base(content)
	{
		MigrateOldSettings(content);
		QuestOfferNotices.Configure(GetSettings<QuestNotificationSettings>(), WriteSettings);
		ApplyPatches();
		Log.Message("[MP Multifaction Compat] loaded: per-faction quests, bestowing ceremony ownership, UI Rethemed series compatibility.");
		LongEventHandler.ExecuteWhenFinished(UIRethemedModule.Initialize);
		LongEventHandler.ExecuteWhenFinished(() =>
		{
			var recoveryHarmony = new Harmony(HarmonyId + ".recoverymessage");
			try { RecoveryMessagePatch.Install(recoveryHarmony); }
			catch (Exception e)
			{ recoveryHarmony.UnpatchAll(recoveryHarmony.Id); Log.Error("[MP Multifaction Compat] RECOVERY MESSAGE PATCH FAILED (rolled back): " + e); }
			var traderHarmony = new Harmony(HarmonyId + ".orbitaltrader");
			try { OrbitalTraderAlertPatch.Install(traderHarmony); }
			catch (Exception e)
			{ traderHarmony.UnpatchAll(traderHarmony.Id); Log.Error("[MP Multifaction Compat] ORBITAL TRADER ALERT PATCH FAILED (rolled back): " + e); }
			var pawnTraderHarmony = new Harmony(HarmonyId + ".pawntrader");
				try { PawnTraderAlertPatch.Install(pawnTraderHarmony); }
				catch (Exception e)
				{ pawnTraderHarmony.UnpatchAll(pawnTraderHarmony.Id); Log.Error("[MP Multifaction Compat] PAWN TRADER ALERT PATCH FAILED (rolled back): " + e); }
				var popupHarmony = new Harmony(HarmonyId + ".researchpopup");
			try { ResearchPopupPatch.Install(popupHarmony); }
			catch (Exception e)
			{ popupHarmony.UnpatchAll(popupHarmony.Id); Log.Error("[MP Multifaction Compat] RESEARCH POPUP PATCH FAILED (rolled back): " + e); }
		});
	}

	public override string SettingsCategory() => "Multifaction Compatibility";

	public override void DoSettingsWindowContents(Rect rect)
	{
		var listing = new Listing_Standard(); listing.Begin(rect);
		listing.Label("Quest-offer icons dismissed here stay hidden after reconnecting. Quests remain available in the quest tab and history.");
		if (listing.ButtonText("Dismiss current quest-offer icons")) QuestOfferNotices.DismissCurrent();
		listing.End();
	}

	public static void ApplyPatches()
	{
		new Harmony(HarmonyId).PatchAll(typeof(MultifactionCompatMod).Assembly);
	}

	private void MigrateOldSettings(ModContentPack content)
	{
		try
		{
			var current = Path.Combine(GenFilePaths.ConfigFolderPath, LoadedModManager.GetSettingsFilename(content.FolderName, GetType().Name));
			var old = Path.Combine(GenFilePaths.ConfigFolderPath, LoadedModManager.GetSettingsFilename(OldSettingsFolder, OldSettingsClass));
			if (File.Exists(current) || !File.Exists(old)) return;
			File.Copy(old, current);
			Log.Message("[MP Multifaction Compat] Carried over the dismissed quest-offer icons from the previous Quest Faction Fix settings.");
		}
		catch (Exception e)
		{
			Log.Warning("[MP Multifaction Compat] Could not carry over the old Quest Faction Fix settings: " + e.Message);
		}
	}
}
