using System;
using HarmonyLib;
using Verse;

namespace MenuMultiplayerFix
{
    public sealed class Entry : Mod
    {
        public Entry(ModContentPack content) : base(content)
        {
            LongEventHandler.ExecuteWhenFinished(() =>
            {
                try
                {
                    MenuStackPatch.Install(new Harmony("simone.menumultiplayerfix"));
                    Log.Message("[Desynctegrator] 1.5.12 meal fix installed. Menu names do not restrict stacking in multiplayer; other stacking rules remain active.");
                }
                catch (Exception e)
                { Log.Error("[MenuMultiplayerFix] MEAL PATCH FAILED: " + e); }
                var conduitHarmony = new Harmony("simone.menumultiplayerfix.conduits");
                try { ConduitTerraformPatch.Install(conduitHarmony); }
                catch (Exception e)
                { conduitHarmony.UnpatchAll(conduitHarmony.Id); Log.Error("[MenuMultiplayerFix] CONDUIT PATCH FAILED (rolled back): " + e); }
                var weddingHarmony = new Harmony("simone.menumultiplayerfix.weddings");
                try { WeddingSyncPatch.Install(weddingHarmony); }
                catch (Exception e)
                { Log.Error("[MenuMultiplayerFix] WEDDING PATCH FAILED: " + e); }

                var portraitHarmony = new Harmony("simone.menumultiplayerfix.romanceportraits");
                try { RomancePortraitPatch.Install(portraitHarmony); }
                catch (Exception e)
                { portraitHarmony.UnpatchAll(portraitHarmony.Id); Log.Error("[MenuMultiplayerFix] ROMANCE PORTRAIT PATCH FAILED (rolled back): " + e); }
                var diplomaticHarmony = new Harmony("simone.menumultiplayerfix.diplomaticmarriage");
                try { DiplomaticMarriagePatch.Install(diplomaticHarmony); }
                catch (Exception e)
                { diplomaticHarmony.UnpatchAll(diplomaticHarmony.Id); Log.Error("[MenuMultiplayerFix] DIPLOMATIC MARRIAGE PATCH FAILED (rolled back): " + e); }
                var researchHarmony = new Harmony("simone.menumultiplayerfix.techadvancing");
                try { TechAdvancingNotificationPatch.Install(researchHarmony); }
                catch (Exception e)
                { researchHarmony.UnpatchAll(researchHarmony.Id); Log.Error("[MenuMultiplayerFix] TECH ADVANCING PATCH FAILED (rolled back): " + e); }
                var niceBillHarmony = new Harmony("simone.menumultiplayerfix.nicebillpreview");
                try { NiceBillPreviewPatch.Install(niceBillHarmony); }
                catch (Exception e)
                { niceBillHarmony.UnpatchAll(niceBillHarmony.Id); Log.Error("[MenuMultiplayerFix] NICE BILL TAB PREVIEW PATCH FAILED (rolled back): " + e); }
                var sunlightHarmony = new Harmony("simone.menumultiplayerfix.sunlight");
                try { SunlightCachePatch.Install(sunlightHarmony); }
                catch (Exception e)
                { sunlightHarmony.UnpatchAll(sunlightHarmony.Id); Log.Error("[MenuMultiplayerFix] SUNLIGHT CACHE PATCH FAILED (rolled back): " + e); }
                var suspendHarmony = new Harmony("simone.menumultiplayerfix.nicebillsuspend");
                try { NiceBillSuspendPatch.Install(suspendHarmony); }
                catch (Exception e)
                { suspendHarmony.UnpatchAll(suspendHarmony.Id); Log.Error("[MenuMultiplayerFix] BILL SUSPEND PATCH FAILED (rolled back): " + e); }
                var moodHarmony = new Harmony("simone.menumultiplayerfix.mood");
                try { MoodCachePatch.Install(moodHarmony); }
                catch (Exception e)
                { moodHarmony.UnpatchAll(moodHarmony.Id); Log.Error("[MenuMultiplayerFix] MOOD CACHE PATCH FAILED (rolled back): " + e); }
                var plantHarmony = new Harmony("simone.menumultiplayerfix.plants");
                try { PlantSocialCachePatch.InstallPlants(plantHarmony); }
                catch (Exception e)
                { plantHarmony.UnpatchAll(plantHarmony.Id); Log.Error("[MenuMultiplayerFix] PLANT THROTTLE PATCH FAILED (rolled back): " + e); }
                var socialHarmony = new Harmony("simone.menumultiplayerfix.socialmode");
                try { PlantSocialCachePatch.InstallSocial(socialHarmony); }
                catch (Exception e)
                { socialHarmony.UnpatchAll(socialHarmony.Id); Log.Error("[MenuMultiplayerFix] SOCIAL MODE CACHE PATCH FAILED (rolled back): " + e); }
                var thresholdHarmony = new Harmony("simone.menumultiplayerfix.mentalthreshold");
                try { MentalThresholdCachePatch.Install(thresholdHarmony); }
                catch (Exception e)
                { thresholdHarmony.UnpatchAll(thresholdHarmony.Id); Log.Error("[MenuMultiplayerFix] MENTAL THRESHOLD PATCH FAILED (rolled back): " + e); }
                var shooHarmony = new Harmony("simone.menumultiplayerfix.shoo");
                try { ShooNotificationPatch.Install(shooHarmony); }
                catch (Exception e)
                { shooHarmony.UnpatchAll(shooHarmony.Id); Log.Error("[MenuMultiplayerFix] SHOO WARNING PATCH FAILED (rolled back): " + e); }
                var seasonHarmony = new Harmony("simone.menumultiplayerfix.season");
                try { SeasonNotificationPatch.Install(seasonHarmony); }
                catch (Exception e)
                { seasonHarmony.UnpatchAll(seasonHarmony.Id); Log.Error("[MenuMultiplayerFix] SEASON NOTIFICATION PATCH FAILED (rolled back): " + e); }
                var animalPlayHarmony = new Harmony("simone.menumultiplayerfix.animalplay");
                try { AnimalPlayNullPatch.Install(animalPlayHarmony); }
                catch (Exception e)
                { animalPlayHarmony.UnpatchAll(animalPlayHarmony.Id); Log.Error("[MenuMultiplayerFix] ANIMAL PLAY PATCH FAILED (rolled back): " + e); }
                var graphicHarmony = new Harmony("simone.menumultiplayerfix.graphicrandom");
                try { GraphicRandomPatch.Install(graphicHarmony); }
                catch (Exception e)
                { graphicHarmony.UnpatchAll(graphicHarmony.Id); Log.Error("[MenuMultiplayerFix] RANDOM GRAPHIC PATCH FAILED (rolled back): " + e); }
                var hostilityHarmony = new Harmony("simone.menumultiplayerfix.hostility");
                try { HostilityCachePatch.Install(hostilityHarmony); }
                catch (Exception e)
                { hostilityHarmony.UnpatchAll(hostilityHarmony.Id); Log.Error("[MenuMultiplayerFix] HOSTILITY CACHE PATCH FAILED (rolled back): " + e); }
            });
        }
    }
}
