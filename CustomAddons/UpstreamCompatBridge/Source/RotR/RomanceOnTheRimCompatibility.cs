using System;
using System.Linq;
using HarmonyLib;
using UpstreamCompatBridge.RotR;
using Verse;

namespace UpstreamCompatBridge;

// Romance on the Rim (telardo.RomanceOnTheRim) has no multiplayer support of its own and
// Multiplayer Compatibility has none for it either. Everything that makes it multiplayer-safe
// lives under Source/RotR/ and is installed from here, each piece in its own Harmony instance
// that is rolled back on failure, so one broken patch cannot take the rest down.
// Expected to be resolved if Multiplayer Compatibility (or Romance on the Rim) ships real support.
internal static class RomanceOnTheRimCompatibility
{
    internal static bool RequiresUpstreamFix { get; private set; }

    internal static void InstallIfNeeded()
    {
        try
        {
            if (AccessTools.TypeByName("RomanceOnTheRim.QuestUtils") == null) return;
            // The patches below use Multiplayer's client types, which are only loadable when the
            // Multiplayer mod is active. Without it (single-player) the bridge's other fixes still
            // work, so this is an optional integration rather than a declared hard dependency.
            if (AccessTools.TypeByName("Multiplayer.Client.Multiplayer") == null) return;
            RequiresUpstreamFix = !UpstreamSupportsRomanceOnTheRim();
            if (!RequiresUpstreamFix)
            {
                Log.Message("[Upstream Compat Bridge] Multiplayer Compatibility appears to support Romance on the Rim; skipping the bridge's own patches.");
                return;
            }
            Install("optionsletters", OptionsLetterSyncPatch.Install);
            Install("weddings", WeddingSyncPatch.Install);
            Install("portraits", RomancePortraitPatch.Install);
            Install("diplomaticmarriage", DiplomaticMarriagePatch.Install);
            Install("cache", PawnsCachePatch.Install);
            Install("longingring", LongingRingSyncPatch.Install);
            Install("commsmarriage", CommsMarriageSyncPatch.Install);
            Install("sendaway", MarriageSendAwayPatch.Install);
            Install("kidneytrade", KidneyTradeDialogPatch.Install);
            Install("notifications", QuestNotificationPatch.Install);
            Install("questowner", QuestOwnerClaimPatch.Install);
        }
        catch (Exception e)
        {
            Log.Error("[Upstream Compat Bridge] Romance on the Rim compatibility failed to start: " + e);
        }
    }

    static void Install(string name, Action<Harmony> install)
    {
        var harmony = new Harmony("angelajfisher.upstreamcompatbridge.rotr." + name);
        try { install(harmony); }
        catch (Exception e)
        {
            harmony.UnpatchAll(harmony.Id);
            Log.Error("[Upstream Compat Bridge] Romance on the Rim '" + name + "' patch failed (rolled back): " + e);
        }
    }

    // Conservative: only a type in Multiplayer Compatibility's own namespace that names the mod counts.
    static bool UpstreamSupportsRomanceOnTheRim()
    {
        try
        {
            return AppDomain.CurrentDomain.GetAssemblies()
                .SelectMany(a => { try { return a.GetTypes(); } catch { return Type.EmptyTypes; } })
                .Any(t => t.Namespace == "Multiplayer.Compat" && t.Name.IndexOf("Romance", StringComparison.OrdinalIgnoreCase) >= 0);
        }
        catch { return false; }
    }
}
