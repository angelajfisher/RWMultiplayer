using System;
using HarmonyLib;
using Verse;

namespace Desynctegrator
{
    public sealed class Entry : Mod
    {
        public Entry(ModContentPack content) : base(content)
        {
            LongEventHandler.ExecuteWhenFinished(() =>
            {
                try
                {
                    MenuStackPatch.Install(new Harmony("simone.desynctegrator"));
                    Log.Message("[Desynctegrator] 1.5.14 meal fix installed. Menu names do not restrict stacking in multiplayer; other stacking rules remain active.");
                }
                catch (Exception e)
                { Log.Error("[Desynctegrator] MEAL PATCH FAILED: " + e); }
                var conduitHarmony = new Harmony("simone.desynctegrator.conduits");
                try { ConduitTerraformPatch.Install(conduitHarmony); }
                catch (Exception e)
                { conduitHarmony.UnpatchAll(conduitHarmony.Id); Log.Error("[Desynctegrator] CONDUIT PATCH FAILED (rolled back): " + e); }
                var weddingHarmony = new Harmony("simone.desynctegrator.weddings");
                try { WeddingSyncPatch.Install(weddingHarmony); }
                catch (Exception e)
                { Log.Error("[Desynctegrator] WEDDING PATCH FAILED: " + e); }

                var portraitHarmony = new Harmony("simone.desynctegrator.romanceportraits");
                try { RomancePortraitPatch.Install(portraitHarmony); }
                catch (Exception e)
                { portraitHarmony.UnpatchAll(portraitHarmony.Id); Log.Error("[Desynctegrator] ROMANCE PORTRAIT PATCH FAILED (rolled back): " + e); }
                var diplomaticHarmony = new Harmony("simone.desynctegrator.diplomaticmarriage");
                try { DiplomaticMarriagePatch.Install(diplomaticHarmony); }
                catch (Exception e)
                { diplomaticHarmony.UnpatchAll(diplomaticHarmony.Id); Log.Error("[Desynctegrator] DIPLOMATIC MARRIAGE PATCH FAILED (rolled back): " + e); }
                var optionsLetterHarmony = new Harmony("simone.desynctegrator.optionsletters");
                try { OptionsLetterSyncPatch.Install(optionsLetterHarmony); }
                catch (Exception e)
                { optionsLetterHarmony.UnpatchAll(optionsLetterHarmony.Id); Log.Error("[Desynctegrator] OPTIONS LETTER PATCH FAILED (rolled back): " + e); }
                var researchHarmony = new Harmony("simone.desynctegrator.techadvancing");
                try { TechAdvancingNotificationPatch.Install(researchHarmony); }
                catch (Exception e)
                { researchHarmony.UnpatchAll(researchHarmony.Id); Log.Error("[Desynctegrator] TECH ADVANCING PATCH FAILED (rolled back): " + e); }
                var niceBillHarmony = new Harmony("simone.desynctegrator.nicebillpreview");
                try { NiceBillPreviewPatch.Install(niceBillHarmony); }
                catch (Exception e)
                { niceBillHarmony.UnpatchAll(niceBillHarmony.Id); Log.Error("[Desynctegrator] NICE BILL TAB PREVIEW PATCH FAILED (rolled back): " + e); }
                var sunlightHarmony = new Harmony("simone.desynctegrator.sunlight");
                try { SunlightCachePatch.Install(sunlightHarmony); }
                catch (Exception e)
                { sunlightHarmony.UnpatchAll(sunlightHarmony.Id); Log.Error("[Desynctegrator] SUNLIGHT CACHE PATCH FAILED (rolled back): " + e); }
                var suspendHarmony = new Harmony("simone.desynctegrator.nicebillsuspend");
                try { NiceBillSuspendPatch.Install(suspendHarmony); }
                catch (Exception e)
                { suspendHarmony.UnpatchAll(suspendHarmony.Id); Log.Error("[Desynctegrator] BILL SUSPEND PATCH FAILED (rolled back): " + e); }
                var moodHarmony = new Harmony("simone.desynctegrator.mood");
                try { MoodCachePatch.Install(moodHarmony); }
                catch (Exception e)
                { moodHarmony.UnpatchAll(moodHarmony.Id); Log.Error("[Desynctegrator] MOOD CACHE PATCH FAILED (rolled back): " + e); }
                var plantHarmony = new Harmony("simone.desynctegrator.plants");
                try { PlantSocialCachePatch.InstallPlants(plantHarmony); }
                catch (Exception e)
                { plantHarmony.UnpatchAll(plantHarmony.Id); Log.Error("[Desynctegrator] PLANT THROTTLE PATCH FAILED (rolled back): " + e); }
                var socialHarmony = new Harmony("simone.desynctegrator.socialmode");
                try { PlantSocialCachePatch.InstallSocial(socialHarmony); }
                catch (Exception e)
                { socialHarmony.UnpatchAll(socialHarmony.Id); Log.Error("[Desynctegrator] SOCIAL MODE CACHE PATCH FAILED (rolled back): " + e); }
                var thresholdHarmony = new Harmony("simone.desynctegrator.mentalthreshold");
                try { MentalThresholdCachePatch.Install(thresholdHarmony); }
                catch (Exception e)
                { thresholdHarmony.UnpatchAll(thresholdHarmony.Id); Log.Error("[Desynctegrator] MENTAL THRESHOLD PATCH FAILED (rolled back): " + e); }
                var shooHarmony = new Harmony("simone.desynctegrator.shoo");
                try { ShooNotificationPatch.Install(shooHarmony); }
                catch (Exception e)
                { shooHarmony.UnpatchAll(shooHarmony.Id); Log.Error("[Desynctegrator] SHOO WARNING PATCH FAILED (rolled back): " + e); }
                var seasonHarmony = new Harmony("simone.desynctegrator.season");
                try { SeasonNotificationPatch.Install(seasonHarmony); }
                catch (Exception e)
                { seasonHarmony.UnpatchAll(seasonHarmony.Id); Log.Error("[Desynctegrator] SEASON NOTIFICATION PATCH FAILED (rolled back): " + e); }
                var graphicHarmony = new Harmony("simone.desynctegrator.graphicrandom");
                try { GraphicRandomPatch.Install(graphicHarmony); }
                catch (Exception e)
                { graphicHarmony.UnpatchAll(graphicHarmony.Id); Log.Error("[Desynctegrator] RANDOM GRAPHIC PATCH FAILED (rolled back): " + e); }
                var hostilityHarmony = new Harmony("simone.desynctegrator.hostility");
                try { HostilityCachePatch.Install(hostilityHarmony); }
                catch (Exception e)
                { hostilityHarmony.UnpatchAll(hostilityHarmony.Id); Log.Error("[Desynctegrator] HOSTILITY CACHE PATCH FAILED (rolled back): " + e); }
                var deepSnowHarmony = new Harmony("simone.desynctegrator.deepsnow");
                try { DeepSnowMapPatch.Install(deepSnowHarmony); }
                catch (Exception e)
                { deepSnowHarmony.UnpatchAll(deepSnowHarmony.Id); Log.Error("[Desynctegrator] DEEP SNOW MAP PATCH FAILED (rolled back): " + e); }
                var hygieneHarmony = new Harmony("simone.desynctegrator.hygienesetup");
                try { HygieneAssemblyScanPatch.Install(hygieneHarmony); }
                catch (Exception e)
                { hygieneHarmony.UnpatchAll(hygieneHarmony.Id); Log.Error("[Desynctegrator] HYGIENE SETUP PATCH FAILED (rolled back): " + e); }
                var visualHarmony = new Harmony("simone.desynctegrator.visualeffects");
                try { VisualEffectsRngPatch.Install(visualHarmony); }
                catch (Exception e)
                { visualHarmony.UnpatchAll(visualHarmony.Id); Log.Error("[Desynctegrator] VISUAL EFFECT RNG PATCH FAILED (rolled back): " + e); }
            });
        }
    }
}
