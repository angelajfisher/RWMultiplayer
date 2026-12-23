using Verse;

namespace UpstreamCompatBridge;

public class OfficialRestoreMarker : Def { }

public sealed class BridgeMod : Mod
{
    private static bool shown;
    // Every independent bridge must add a marker here, generated only when its
    // original upstream mod supplies all definitions or behavior it replaces.
    private static readonly string[] RequiredUpstreamMarkers = { "UpstreamCompatBridge_OfficialRestore" };

    public BridgeMod(ModContentPack content) : base(content)
    {
        GeneAssistantCompatibility.InstallIfNeeded();
        // Must run here, not in the deferred block: it has to hook Multiplayer Compatibility before its
        // own ExecuteWhenFinished attempt, which starts only after every Mod constructor has run.
        AdvancedResourceProcessorSyncFix.InstallIfNeeded();
        BiocodeCompatibility.Install();
        // Must run before StaticConstructorOnStartup, which is when VREAndroids' constructor first runs.
        AndroidsSnapOutCompatibility.InstallIfNeeded();
        LongEventHandler.ExecuteWhenFinished(() =>
        {
            // First: this must register texture aliases before any def's graphics load.
            DoormatsTextureCaseFix.InstallIfNeeded();
            AnimalBehaviourGizmoSyncFix.InstallIfNeeded();
            AnimalPlayNullPatch.InstallIfNeeded();
            RealDiningMoodlessPatch.InstallIfNeeded();
            OpenTheWindowsGhostPatch.InstallIfNeeded();
            RomanceOnTheRimCompatibility.InstallIfNeeded();
            VefLoadCacheRepair.InstallIfNeeded();
            GroupedMedicalCareSync.InstallIfNeeded();
            if (shown) return;
            if (RomanceOnTheRimCompatibility.RequiresUpstreamFix) return;
            if (GeneAssistantCompatibility.RequiresUpstreamFix) return;
            if (AnimalBehaviourGizmoSyncFix.RequiresUpstreamFix) return;
            if (AdvancedResourceProcessorSyncFix.RequiresUpstreamFix) return;
            if (AnimalPlayNullPatch.RequiresUpstreamFix) return;
            if (RealDiningMoodlessPatch.RequiresUpstreamFix) return;
            if (OpenTheWindowsGhostPatch.RequiresUpstreamFix) return;
            if (DoormatsTextureCaseFix.RequiresUpstreamFix) return;
            if (VefLoadCacheRepair.RequiresUpstreamFix) return;
            if (GroupedMedicalCareSync.RequiresUpstreamFix) return;
            if (AndroidsSnapOutCompatibility.RequiresUpstreamFix) return;
            if (BiocodeCompatibility.HasDuplicateWeaponComponents()) return;
            foreach (string marker in RequiredUpstreamMarkers)
                if (DefDatabase<OfficialRestoreMarker>.GetNamedSilentFail(marker) == null)
                    return;
            Log.Message("[Upstream Compat Bridge] All upstream readiness markers are present.");
            if (Find.WindowStack == null) return;

            shown = true;
            Log.Message("[Upstream Compat Bridge] All upstream readiness markers are present; showing the removal-test notice.");
            Find.WindowStack.Add(new Dialog_MessageBox(
                "The upstream mods now provide all fixes covered by the Temporary 1.7 Compatibility Bridge. " +
                "Back up your save and test loading it without the bridge before removing the mod. " +
                "Other compatibility issues may still need attention."));
        });
    }
}
