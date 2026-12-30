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
                var researchHarmony = new Harmony("simone.desynctegrator.techadvancing");
                try { TechAdvancingNotificationPatch.Install(researchHarmony); }
                catch (Exception e)
                { researchHarmony.UnpatchAll(researchHarmony.Id); Log.Error("[Desynctegrator] TECH ADVANCING PATCH FAILED (rolled back): " + e); }
                var niceBillHarmony = new Harmony("simone.desynctegrator.nicebillpreview");
                try { NiceBillPreviewPatch.Install(niceBillHarmony); }
                catch (Exception e)
                { niceBillHarmony.UnpatchAll(niceBillHarmony.Id); Log.Error("[Desynctegrator] NICE BILL TAB PREVIEW PATCH FAILED (rolled back): " + e); }
                var suspendHarmony = new Harmony("simone.desynctegrator.nicebillsuspend");
                try { NiceBillSuspendPatch.Install(suspendHarmony); }
                catch (Exception e)
                { suspendHarmony.UnpatchAll(suspendHarmony.Id); Log.Error("[Desynctegrator] BILL SUSPEND PATCH FAILED (rolled back): " + e); }
                var countHarmony = new Harmony("simone.desynctegrator.nicebillcount");
                try { NiceBillCountPatch.Install(countHarmony); }
                catch (Exception e)
                { countHarmony.UnpatchAll(countHarmony.Id); Log.Error("[Desynctegrator] BILL COUNT PATCH FAILED (rolled back): " + e); }
                var cutPlantsHarmony = new Harmony("simone.desynctegrator.cutplants");
                try { CutPlantsNotificationPatch.Install(cutPlantsHarmony); }
                catch (Exception e)
                { cutPlantsHarmony.UnpatchAll(cutPlantsHarmony.Id); Log.Error("[Desynctegrator] CUT PLANTS WARNING PATCH FAILED (rolled back): " + e); }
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
                var deepSnowHarmony = new Harmony("simone.desynctegrator.deepsnow");
                try { DeepSnowMapPatch.Install(deepSnowHarmony); }
                catch (Exception e)
                { deepSnowHarmony.UnpatchAll(deepSnowHarmony.Id); Log.Error("[Desynctegrator] DEEP SNOW MAP PATCH FAILED (rolled back): " + e); }
                var hygieneHarmony = new Harmony("simone.desynctegrator.hygienesetup");
                try { HygieneAssemblyScanPatch.Install(hygieneHarmony); }
                catch (Exception e)
                { hygieneHarmony.UnpatchAll(hygieneHarmony.Id); Log.Error("[Desynctegrator] HYGIENE SETUP PATCH FAILED (rolled back): " + e); }
                var hygieneWanderHarmony = new Harmony("simone.desynctegrator.hygienewander");
                try { HygieneWanderRoomRolePatch.Install(hygieneWanderHarmony); }
                catch (Exception e)
                { hygieneWanderHarmony.UnpatchAll(hygieneWanderHarmony.Id); Log.Error("[Desynctegrator] HYGIENE WANDER PATCH FAILED (rolled back): " + e); }
                var visualHarmony = new Harmony("simone.desynctegrator.visualeffects");
                try { VisualEffectsRngPatch.Install(visualHarmony); }
                catch (Exception e)
                { visualHarmony.UnpatchAll(visualHarmony.Id); Log.Error("[Desynctegrator] VISUAL EFFECT RNG PATCH FAILED (rolled back): " + e); }
                var idleBubbleHarmony = new Harmony("simone.desynctegrator.idlebubble");
                try { IdleThinkingBubblePatch.Install(idleBubbleHarmony); }
                catch (Exception e)
                { idleBubbleHarmony.UnpatchAll(idleBubbleHarmony.Id); Log.Error("[Desynctegrator] IDLE THINKING BUBBLE PATCH FAILED (rolled back): " + e); }
                var tuckedCommandsHarmony = new Harmony("simone.desynctegrator.tuckedcommands");
                try { TuckedFurnitureCommandsPatch.Install(tuckedCommandsHarmony); }
                catch (Exception e)
                { tuckedCommandsHarmony.UnpatchAll(tuckedCommandsHarmony.Id); Log.Error("[Desynctegrator] TUCKED FURNITURE COMMANDS PATCH FAILED (rolled back): " + e); }
                var tuckedSettingsHarmony = new Harmony("simone.desynctegrator.tuckedsettings");
                try { TuckedFurnitureSettingsSync.Install(tuckedSettingsHarmony); }
                catch (Exception e)
                { tuckedSettingsHarmony.UnpatchAll(tuckedSettingsHarmony.Id); TuckedFurnitureSettingsSync.Available = false; Log.Error("[Desynctegrator] TUCKED FURNITURE SETTINGS PATCH FAILED (rolled back): " + e); }
                var animalFoodHarmony = new Harmony("simone.desynctegrator.assignanimalfood");
                try { AssignAnimalFoodSync.Install(animalFoodHarmony); }
                catch (Exception e)
                { animalFoodHarmony.UnpatchAll(animalFoodHarmony.Id); AssignAnimalFoodSync.Available = false; Log.Error("[Desynctegrator] ASSIGN ANIMAL FOOD SYNC FAILED (rolled back): " + e); }
            });
        }
    }
}
