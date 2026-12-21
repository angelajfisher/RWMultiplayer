using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using HarmonyLib;
using Multiplayer.API;
using RimWorld;
using UnityEngine;
using Verse;

namespace Desynctegrator
{
    // Tucked Furniture's mod settings (how far furniture may be moved, how far it must move to stop
    // costing path, whether chairs are auto-tucked, ...) are per-machine, yet they feed path costs
    // and the offsets given to newly built furniture. In multiplayer every player must use the
    // host's values. They live in this game component, so they travel with the save/join snapshot;
    // while a multiplayer session is active, Tucked Furniture's static Settings reference points at
    // a copy built from them. Settings the host changes are sent to everyone as a sync command.
    public sealed class TuckedFurnitureSettingsComponent : GameComponent
    {
        internal string packed;
        int frame;

        public TuckedFurnitureSettingsComponent(Game game)
        {
            if (TuckedFurnitureSettingsSync.Available) packed = TuckedFurnitureSettingsSync.ReadLocal().Serialize();
        }

        public override void ExposeData()
        {
            if (!TuckedFurnitureSettingsSync.Available) return;
            // Outside multiplayer the local settings are the truth, so a save always carries them.
            if (Scribe.mode == LoadSaveMode.Saving && !MP.IsInMultiplayer) packed = TuckedFurnitureSettingsSync.ReadLocal().Serialize();
            Scribe_Values.Look(ref packed, "packed");
            if (Scribe.mode == LoadSaveMode.LoadingVars) TuckedFurnitureSettingsSync.OnLoaded(this);
        }

        public override void GameComponentUpdate()
        {
            if (!TuckedFurnitureSettingsSync.Available) return;
            // Idle single-player frames only need an occasional look at the local settings.
            if (!MP.IsInMultiplayer && !TuckedFurnitureSettingsSync.ShadowOn && ++frame % 30 != 0) return;
            TuckedFurnitureSettingsSync.OnUpdate(this);
        }
    }

    internal sealed class TuckedFurnitureSyncedValues
    {
        // Maximum offsets E,W,N,S then zero-path-cost offsets E,W,N,S.
        internal readonly float[] F = { 0.6f, 0.6f, 0.5f, 0.5f, 0.5f, 0.5f, 0.45f, 0.45f };
        // AutoTuckChairs, ResetSittableWhenInUseByDefault, ResetBedsWhenInUseByDefault,
        // KeepPathCostWhileUntuckedInUse, AllowNonMinifiableBuildings, AllowExperimentalRealtimeFurniture.
        internal readonly bool[] B = { true, true, false, false, false, false };
        // Per-def untuck overrides as "defName:1,defName:0".
        internal string O = "";

        internal string Serialize()
        {
            var sb = new StringBuilder();
            for (int i = 0; i < F.Length; i++) sb.Append(i == 0 ? "" : ",").Append(F[i].ToString("R", CultureInfo.InvariantCulture));
            sb.Append('|');
            foreach (var b in B) sb.Append(b ? '1' : '0');
            return sb.Append('|').Append(O ?? "").ToString();
        }

        internal static TuckedFurnitureSyncedValues Parse(string s)
        {
            if (string.IsNullOrEmpty(s)) return null;
            var parts = s.Split(new[] { '|' }, 3);
            if (parts.Length != 3) return null;
            var f = parts[0].Split(',');
            if (f.Length != 8 || parts[1].Length != 6) return null;
            var v = new TuckedFurnitureSyncedValues();
            for (int i = 0; i < 8; i++)
            {
                if (!float.TryParse(f[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var x) || float.IsNaN(x) || float.IsInfinity(x)) return null;
                v.F[i] = Mathf.Clamp(x, 0.01f, 1f); // same range Tucked Furniture clamps its own settings to
            }
            for (int i = 0; i < 6; i++) v.B[i] = parts[1][i] == '1';
            v.O = parts[2];
            return v;
        }
    }

    internal static class TuckedFurnitureSettingsSync
    {
        static Type modType, settingsType, dirType, overrideType;
        static MethodInfo settingsSetter, configureRealtime, notifyChanged;
        static FieldInfo fMax, fZero, dE, dW, dN, dS, ovName, ovFlag, modSettingsField, fOverrides;
        static readonly string[] BoolFields =
        {
            "AutoTuckChairs", "ResetSittableWhenInUseByDefault", "ResetBedsWhenInUseByDefault",
            "KeepPathCostWhileUntuckedInUse", "AllowNonMinifiableBuildings", "AllowExperimentalRealtimeFurniture",
        };
        static object local, shadow;
        static TuckedFurnitureSettingsComponent active;
        static string lastWritten;
        static bool allowNotify, drawingLocal;
        internal static bool Available;
        internal static bool ShadowOn;

        internal static void Install(Harmony h)
        {
            modType = AccessTools.TypeByName("TuckedFurniture.TuckedFurnitureMod");
            settingsType = AccessTools.TypeByName("TuckedFurniture.TuckedFurnitureSettings");
            dirType = AccessTools.TypeByName("TuckedFurniture.DirectionalValues");
            overrideType = AccessTools.TypeByName("TuckedFurniture.DefResetWhenInUseOverride");
            if (modType == null) return;
            if (settingsType == null || dirType == null || overrideType == null)
                throw new InvalidOperationException("Unsupported Tucked Furniture settings types.");
            settingsSetter = AccessTools.PropertySetter(modType, "Settings") ?? throw new InvalidOperationException("Tucked Furniture Settings setter not found.");
            configureRealtime = AccessTools.Method("TuckedFurniture.ExperimentalRealtimeSupport:Configure");
            notifyChanged = AccessTools.Method("TuckedFurniture.FurnitureAdjuster:NotifyThresholdSettingsChanged")
                ?? throw new InvalidOperationException("Tucked Furniture settings notification not found.");
            modSettingsField = AccessTools.Field(typeof(Mod), "modSettings");
            fMax = F(settingsType, "MaximumOffsets"); fZero = F(settingsType, "ZeroPathCostOffsets");
            fOverrides = F(settingsType, "ResetWhenInUseOverrides");
            dE = F(dirType, "East"); dW = F(dirType, "West"); dN = F(dirType, "North"); dS = F(dirType, "South");
            ovName = F(overrideType, "DefName"); ovFlag = F(overrideType, "ResetWhenInUse");
            foreach (var n in BoolFields) F(settingsType, n);
            local = LocalSettings() ?? throw new InvalidOperationException("Tucked Furniture settings are not loaded.");
            Available = true;
            lastWritten = ReadLocal().Serialize();

            MP.RegisterSyncMethod(typeof(TuckedFurnitureSettingsSync), nameof(ApplyHostSettings));
            var self = typeof(TuckedFurnitureSettingsSync);
            h.Patch(notifyChanged, prefix: new HarmonyMethod(self, nameof(NotifyPrefix)));
            h.Patch(AccessTools.Method(modType, "DoSettingsWindowContents"),
                prefix: new HarmonyMethod(self, nameof(BeginLocalDraw)) { priority = Priority.First },
                finalizer: new HarmonyMethod(self, nameof(EndLocalDraw)) { priority = Priority.Last });
            h.Patch(AccessTools.Method(typeof(Mod), "WriteSettings"), postfix: new HarmonyMethod(self, nameof(AfterWrite)));
            h.Patch(AccessTools.Method(typeof(GenScene), "GoToMainMenu"), prefix: new HarmonyMethod(self, nameof(LeavingGame)));
            Log.Message("[Desynctegrator] Tucked Furniture settings are host-authoritative in multiplayer.");
        }

        static FieldInfo F(Type t, string name) =>
            AccessTools.Field(t, name) ?? throw new InvalidOperationException("Unsupported Tucked Furniture field: " + t.Name + "." + name);

        static object LocalSettings()
        {
            var mod = LoadedModManager.ModHandles.FirstOrDefault(m => m.GetType() == modType);
            return mod == null ? null : modSettingsField.GetValue(mod);
        }

        internal static TuckedFurnitureSyncedValues ReadLocal()
        {
            var v = new TuckedFurnitureSyncedValues();
            ReadDirectional(fMax.GetValue(local), v.F, 0);
            ReadDirectional(fZero.GetValue(local), v.F, 4);
            for (int i = 0; i < BoolFields.Length; i++) v.B[i] = (bool)F(settingsType, BoolFields[i]).GetValue(local);
            var parts = new List<string>();
            if (fOverrides.GetValue(local) is IEnumerable items)
                foreach (var item in items)
                {
                    var name = item == null ? null : ovName.GetValue(item) as string;
                    if (string.IsNullOrEmpty(name) || name.IndexOfAny(new[] { ',', ':', '|' }) >= 0) continue;
                    parts.Add(name + ":" + ((bool)ovFlag.GetValue(item) ? "1" : "0"));
                }
            v.O = string.Join(",", parts);
            return v;
        }

        static void ReadDirectional(object d, float[] into, int at)
        {
            if (d == null) return;
            into[at] = (float)dE.GetValue(d); into[at + 1] = (float)dW.GetValue(d);
            into[at + 2] = (float)dN.GetValue(d); into[at + 3] = (float)dS.GetValue(d);
        }

        // A copy of the local settings with every gameplay-affecting value replaced by the host's.
        // Display-only options (adjustment window, path-cost bar) stay the player's own.
        static object BuildShadow(TuckedFurnitureSyncedValues v)
        {
            var s = Activator.CreateInstance(settingsType);
            foreach (var f in settingsType.GetFields(BindingFlags.Public | BindingFlags.Instance)) f.SetValue(s, f.GetValue(local));
            fMax.SetValue(s, Activator.CreateInstance(dirType, v.F[0], v.F[1], v.F[2], v.F[3]));
            fZero.SetValue(s, Activator.CreateInstance(dirType, v.F[4], v.F[5], v.F[6], v.F[7]));
            for (int i = 0; i < BoolFields.Length; i++) F(settingsType, BoolFields[i]).SetValue(s, v.B[i]);
            var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(overrideType));
            foreach (var entry in (v.O ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = entry.Split(':');
                if (kv.Length != 2) continue;
                var item = Activator.CreateInstance(overrideType);
                ovName.SetValue(item, kv[0]); ovFlag.SetValue(item, kv[1] == "1");
                list.Add(item);
            }
            fOverrides.SetValue(s, list);
            return s;
        }

        static void Activate(TuckedFurnitureSettingsComponent comp)
        {
            active = comp;
            var v = TuckedFurnitureSyncedValues.Parse(comp.packed) ?? ReadLocal();
            shadow = BuildShadow(v);
            settingsSetter.Invoke(null, new[] { shadow });
            ShadowOn = true;
            Configure(v.B[5]);
        }

        static void Deactivate()
        {
            if (!ShadowOn) return;
            ShadowOn = false;
            shadow = null;
            settingsSetter.Invoke(null, new[] { local });
            Configure((bool)F(settingsType, BoolFields[5]).GetValue(local));
        }

        static void Configure(bool realtime) => configureRealtime?.Invoke(null, new object[] { realtime });

        internal static void OnLoaded(TuckedFurnitureSettingsComponent comp)
        {
            active = comp;
            if (MP.IsInMultiplayer) Activate(comp); else Deactivate();
        }

        internal static void OnUpdate(TuckedFurnitureSettingsComponent comp)
        {
            if (MP.IsInMultiplayer)
            {
                if (!ShadowOn || active != comp) Activate(comp);
                return;
            }
            active = comp;
            Deactivate();
            var current = ReadLocal().Serialize();
            if (comp.packed != current) comp.packed = current;
        }

        // Runs on every peer at the same tick: adopts the host's settings and re-derives the
        // clamped offsets and path costs of all furniture from them.
        public static void ApplyHostSettings(string payload)
        {
            var comp = Current.Game?.GetComponent<TuckedFurnitureSettingsComponent>();
            var v = TuckedFurnitureSyncedValues.Parse(payload);
            if (comp == null || v == null) return;
            comp.packed = v.Serialize();
            if (MP.IsInMultiplayer) Activate(comp);
            allowNotify = true;
            try { notifyChanged.Invoke(null, null); }
            finally { allowNotify = false; }
        }

        // The mod's settings page calls this when a value changes, using whatever its Settings
        // reference points at. In multiplayer only ApplyHostSettings may do so.
        static bool NotifyPrefix() => allowNotify || !MP.IsInMultiplayer;

        // The settings page must edit the player's own values, not the host's copy.
        static void BeginLocalDraw()
        {
            if (!ShadowOn) return;
            drawingLocal = true;
            settingsSetter.Invoke(null, new[] { local });
        }

        static void EndLocalDraw()
        {
            if (!drawingLocal) return;
            drawingLocal = false;
            if (ShadowOn && active != null) Activate(active);
        }

        static void AfterWrite(Mod __instance)
        {
            if (__instance == null || __instance.GetType() != modType) return;
            var mine = ReadLocal().Serialize();
            var edited = mine != lastWritten;
            lastWritten = mine;
            if (!MP.IsInMultiplayer || Current.ProgramState != ProgramState.Playing) return;
            if (MP.IsHosting)
            {
                if (mine != active?.packed) ApplyHostSettings(mine);
            }
            else if (edited) Messages.Message("Tucked Furniture settings are controlled by the host in multiplayer. Your changes were saved but won't take effect until you host or play alone.",
                MessageTypeDefOf.RejectInput, false);
        }

        static void LeavingGame() => Deactivate();
    }
}
