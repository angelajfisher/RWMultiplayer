using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using HarmonyLib;
using Multiplayer.API;
using RimWorld;
using UnityEngine;
using Verse;

namespace Desynctegrator
{
    // Tucked Furniture's gizmos and adjustment window change a thing's offsets/shrink/mirror/untuck
    // preference and then rebuild that thing's path-cost footprint, all directly on the local
    // machine. Path costs are simulation state, so those actions are rerouted through Multiplayer
    // sync commands that every peer executes at the same tick.
    internal static class TuckedFurnitureCommandsPatch
    {
        static Type compType, rotationType;
        static MethodInfo changed, setPlanarOffset, snap, clampAltitude, cyclePlanar, cycleAltitude, adjusterRefresh;
        static PropertyInfo is3DActive;
        static FieldInfo copiedSettings;
        static readonly Dictionary<string, MethodInfo> simple = new Dictionary<string, MethodInfo>();
        static readonly string[] SimpleNames =
        {
            "ToggleResetWhenInUse", "ResetSavedRotationOffsets", "MirrorOffsets", "MirrorEastWestOffset",
            "MirrorSouthNorthOffset", "ToggleGraphicMirrors", "ToggleGraphicEastWest", "ToggleGraphicSouthNorth",
        };
        static readonly string[] RotationFields = { "northOffsets", "eastOffsets", "southOffsets", "westOffsets" };
        // Gravship landing calls the public mirror methods from simulation-side code; never reroute those.
        [ThreadStatic] static int gravshipDepth;

        internal static void Install(Harmony h)
        {
            compType = AccessTools.TypeByName("TuckedFurniture.CompTuckedFurniture");
            if (compType == null) return;
            rotationType = AccessTools.TypeByName("TuckedFurniture.RotationOffsets");
            var adjuster = AccessTools.TypeByName("TuckedFurniture.FurnitureAdjuster");
            var iso = AccessTools.TypeByName("TuckedFurniture.IsoRimCompatibility");
            changed = Need(AccessTools.Method(compType, "Changed"), "Changed");
            setPlanarOffset = Need(AccessTools.Method(compType, "SetPlanarOffset"), "SetPlanarOffset");
            snap = Need(AccessTools.Method(compType, "Snap"), "Snap");
            clampAltitude = Need(AccessTools.Method(compType, "ClampAltitude"), "ClampAltitude");
            cyclePlanar = Need(AccessTools.Method(compType, "CyclePlanarOffset"), "CyclePlanarOffset");
            cycleAltitude = Need(AccessTools.Method(compType, "CycleAltitudeOffset"), "CycleAltitudeOffset");
            adjusterRefresh = Need(AccessTools.Method(adjuster, "Refresh"), "FurnitureAdjuster.Refresh");
            is3DActive = AccessTools.Property(iso, "Is3DActive") ?? throw new InvalidOperationException("Tucked Furniture Is3DActive not found.");
            copiedSettings = AccessTools.Field(adjuster, "CopiedSettings") ?? throw new InvalidOperationException("Tucked Furniture clipboard not found.");
            var resetToDefault = Need(AccessTools.Method(compType, "ResetToDefault"), "ResetToDefault");
            var cycleShrink = Need(AccessTools.Method(compType, "CycleShrink"), "CycleShrink");
            var paste = Need(AccessTools.Method(compType, "PasteSettings"), "PasteSettings");
            foreach (var n in SimpleNames) simple[n] = Need(AccessTools.Method(compType, n), n);
            var gravship = Need(AccessTools.Method(compType, "ApplyGravshipRotation"), "ApplyGravshipRotation");

            // Every change is made against the thing's own map, like the gizmo that triggered it.
            Register(nameof(RunSimple)); Register(nameof(CyclePlanar)); Register(nameof(CycleAltitude));
            Register(nameof(CycleShrinkSynced)); Register(nameof(ResetSynced)); Register(nameof(PasteSynced));

            var first = Priority.First;
            foreach (var m in simple.Values)
                h.Patch(m, prefix: new HarmonyMethod(typeof(TuckedFurnitureCommandsPatch), nameof(SimplePrefix)) { priority = first });
            h.Patch(cyclePlanar, prefix: new HarmonyMethod(typeof(TuckedFurnitureCommandsPatch), nameof(CyclePlanarPrefix)) { priority = first });
            h.Patch(cycleAltitude, prefix: new HarmonyMethod(typeof(TuckedFurnitureCommandsPatch), nameof(CycleAltitudePrefix)) { priority = first });
            h.Patch(cycleShrink, prefix: new HarmonyMethod(typeof(TuckedFurnitureCommandsPatch), nameof(CycleShrinkPrefix)) { priority = first });
            h.Patch(resetToDefault, prefix: new HarmonyMethod(typeof(TuckedFurnitureCommandsPatch), nameof(ResetPrefix)) { priority = first });
            h.Patch(paste, prefix: new HarmonyMethod(typeof(TuckedFurnitureCommandsPatch), nameof(PastePrefix)) { priority = first });
            h.Patch(gravship,
                prefix: new HarmonyMethod(typeof(TuckedFurnitureCommandsPatch), nameof(GravshipBegin)),
                finalizer: new HarmonyMethod(typeof(TuckedFurnitureCommandsPatch), nameof(GravshipEnd)));
            Log.Message("[Desynctegrator] Tucked Furniture adjustments synchronized.");
        }

        static MethodInfo Need(MethodInfo m, string name) =>
            m ?? throw new InvalidOperationException("Unsupported Tucked Furniture method: " + name);

        static void Register(string name) =>
            MP.RegisterSyncMethod(typeof(TuckedFurnitureCommandsPatch), name)
                .SetContext(SyncContext.CurrentMap).CancelIfAnyArgNull();

        // Only actions the player took in the interface are rerouted. Sync commands, ticks and
        // loads all see InInterface == false and run the original code.
        static bool Reroute() => MP.IsInMultiplayer && MP.InInterface && gravshipDepth == 0;
        static bool Local3D() => (bool)is3DActive.GetValue(null);

        static void GravshipBegin() => gravshipDepth++;
        static void GravshipEnd() { if (gravshipDepth > 0) gravshipDepth--; }

        static bool SimplePrefix(ThingComp __instance, MethodBase __originalMethod)
        {
            if (!Reroute()) return true;
            RunSimple(__instance, __originalMethod.Name);
            return false;
        }
        static bool CyclePlanarPrefix(ThingComp __instance, bool horizontal, bool reverse, float increment)
        {
            if (!Reroute()) return true;
            CyclePlanar(__instance, horizontal, reverse, increment);
            return false;
        }
        static bool CycleAltitudePrefix(ThingComp __instance, bool reverse, float increment)
        {
            if (!Reroute()) return true;
            CycleAltitude(__instance, reverse, increment);
            return false;
        }
        // The 2D and 3D (IsoRim) shrink values are separate fields chosen by a per-player view
        // toggle, so the sender's view is part of the command.
        static bool CycleShrinkPrefix(ThingComp __instance, bool horizontal, bool reverse, float increment)
        {
            if (!Reroute()) return true;
            CycleShrinkSynced(__instance, horizontal, reverse, increment, Local3D());
            return false;
        }
        static bool ResetPrefix(ThingComp __instance)
        {
            if (!Reroute()) return true;
            ResetSynced(__instance, Local3D());
            return false;
        }
        // Paste reads a per-player clipboard, so its contents travel with the command.
        static bool PastePrefix(ThingComp __instance)
        {
            if (!Reroute()) return true;
            var clip = copiedSettings.GetValue(null);
            if (clip != null) PasteSynced(__instance, Local3D(), SerializeClipboard(clip));
            return false;
        }

        static bool Valid(ThingComp comp) => comp?.parent != null && comp.parent.Spawned && !comp.parent.Destroyed;

        public static void RunSimple(ThingComp comp, string name)
        {
            if (!Valid(comp) || name == null || !simple.TryGetValue(name, out var method)) return;
            method.Invoke(comp, null);
        }
        public static void CyclePlanar(ThingComp comp, bool horizontal, bool reverse, float increment)
        {
            if (!Valid(comp) || !Finite(increment)) return;
            cyclePlanar.Invoke(comp, new object[] { horizontal, reverse, increment });
        }
        public static void CycleAltitude(ThingComp comp, bool reverse, float increment)
        {
            if (!Valid(comp) || !Finite(increment)) return;
            cycleAltitude.Invoke(comp, new object[] { reverse, increment });
        }
        public static void CycleShrinkSynced(ThingComp comp, bool horizontal, bool reverse, float increment, bool is3D)
        {
            if (!Valid(comp) || !Finite(increment)) return;
            var field = AccessTools.Field(compType, ShrinkField(horizontal, is3D));
            int steps = Mathf.Clamp(Mathf.RoundToInt(-(float)field.GetValue(comp) * 100f), 0, 40);
            int delta = Mathf.RoundToInt(increment * 100f);
            steps += reverse ? -delta : delta;
            if (steps < 0) steps = 40; else if (steps > 40) steps = 0;
            field.SetValue(comp, steps * -0.01f);
            adjusterRefresh.Invoke(null, new object[] { comp.parent });
        }
        public static void ResetSynced(ThingComp comp, bool is3D)
        {
            if (!Valid(comp)) return;
            SetField(comp, ShrinkField(true, is3D), 0f);
            SetField(comp, ShrinkField(false, is3D), 0f);
            setPlanarOffset.Invoke(comp, new object[] { Vector2.zero, false });
            SetField(comp, "altitudeOffset", 0f);
            SetField(comp, "mirrorGraphicEastWest", false);
            SetField(comp, "mirrorGraphicSouthNorth", false);
            changed.Invoke(comp, null);
        }
        public static void PasteSynced(ThingComp comp, bool is3D, string payload)
        {
            if (!Valid(comp) || string.IsNullOrEmpty(payload)) return;
            var p = payload.Split(';');
            if (p.Length != 11) return;
            float F(int i) => float.Parse(p[i], CultureInfo.InvariantCulture);
            SetField(comp, ShrinkField(true, is3D), snap.Invoke(null, new object[] { F(0), 0.01f, -0.4f, 0f }));
            SetField(comp, ShrinkField(false, is3D), snap.Invoke(null, new object[] { F(1), 0.01f, -0.4f, 0f }));
            setPlanarOffset.Invoke(comp, new object[] { new Vector2(F(2), F(3)), false });
            SetField(comp, "altitudeOffset", clampAltitude.Invoke(null, new object[] { F(4) }));
            SetField(comp, "mirrorGraphicEastWest", p[5] == "1");
            SetField(comp, "mirrorGraphicSouthNorth", p[6] == "1");
            if (ModsConfig.OdysseyActive)
                for (int i = 0; i < 4; i++) SetField(comp, RotationFields[i], ParseRotation(p[7 + i]));
            changed.Invoke(comp, null);
        }

        static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
        static string ShrinkField(bool horizontal, bool is3D) =>
            (horizontal ? "horizontalShrink" : "verticalShrink") + (is3D ? "3D" : "");
        static void SetField(object target, string name, object value) =>
            AccessTools.Field(compType, name).SetValue(target, value);

        static string Num(float v) => v.ToString("R", CultureInfo.InvariantCulture);
        static string SerializeClipboard(object clip)
        {
            var t = clip.GetType();
            float F(string n) => (float)t.GetField(n).GetValue(clip);
            bool B(string n) => (bool)t.GetField(n).GetValue(clip);
            return string.Join(";", Num(F("HorizontalShrink")), Num(F("VerticalShrink")), Num(F("HorizontalOffset")),
                Num(F("VerticalOffset")), Num(F("AltitudeOffset")), B("MirrorGraphicEastWest") ? "1" : "0",
                B("MirrorGraphicSouthNorth") ? "1" : "0", SerializeRotation(t.GetField("NorthOffsets").GetValue(clip)),
                SerializeRotation(t.GetField("EastOffsets").GetValue(clip)), SerializeRotation(t.GetField("SouthOffsets").GetValue(clip)),
                SerializeRotation(t.GetField("WestOffsets").GetValue(clip)));
        }
        static string SerializeRotation(object o)
        {
            if (o == null) return "n";
            float F(string n) => (float)rotationType.GetField(n).GetValue(o);
            return Num(F("Horizontal")) + "," + Num(F("Vertical")) + "," + Num(F("Altitude"));
        }
        static object ParseRotation(string s)
        {
            if (s == "n") return null;
            var v = s.Split(',');
            if (v.Length != 3) return null;
            var args = new object[]
            {
                float.Parse(v[0], CultureInfo.InvariantCulture), float.Parse(v[1], CultureInfo.InvariantCulture),
                float.Parse(v[2], CultureInfo.InvariantCulture),
            };
            return Activator.CreateInstance(rotationType, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance, null, args, null);
        }
    }
}
