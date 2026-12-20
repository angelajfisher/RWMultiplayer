using System;
using HarmonyLib;
using Verse;

namespace GameplayNiceties;

public sealed class Entry : Mod
{
    public Entry(ModContentPack content) : base(content)
    {
        LongEventHandler.ExecuteWhenFinished(() =>
        {
            WallTelevisionPatch.Install();
            RestUntilHealedPatch.Install();
            var traderHarmony = new Harmony("angelajfisher.gameplayniceties.orbitaltrader");
            try { OrbitalTraderAlertPatch.Install(traderHarmony); }
            catch (Exception e)
            { traderHarmony.UnpatchAll(traderHarmony.Id); Log.Error("[GameplayNiceties] ORBITAL TRADER ALERT PATCH FAILED (rolled back): " + e); }
            var popupHarmony = new Harmony("angelajfisher.gameplayniceties.researchpopup");
            try { ResearchPopupPatch.Install(popupHarmony); }
            catch (Exception e)
            { popupHarmony.UnpatchAll(popupHarmony.Id); Log.Error("[GameplayNiceties] RESEARCH POPUP PATCH FAILED (rolled back): " + e); }
        });
    }
}
