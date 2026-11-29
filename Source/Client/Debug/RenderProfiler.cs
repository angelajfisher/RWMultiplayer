using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using HarmonyLib;
using Multiplayer.Common;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Debug = UnityEngine.Debug;

namespace Multiplayer.Client;

public static class RenderProfiler
{
    private const string HarmonyId = "rwmt.Multiplayer.render-profile";
    private const int MaxTargets = 256, MaxFrames = 8192;
    private static readonly (Type, string)[] roots = {
        (typeof(DynamicDrawManager), nameof(DynamicDrawManager.DrawDynamicThings)),
        (typeof(MapDrawer), nameof(MapDrawer.DrawMapMesh)),
        (typeof(WindowStack), nameof(WindowStack.WindowStackOnGUI)),
        (typeof(MainButtonsRoot), nameof(MainButtonsRoot.MainButtonsOnGUI)),
        (typeof(UIRoot_Play), nameof(UIRoot_Play.UIRootUpdate)),
        (typeof(TickManager), nameof(TickManager.TickManagerUpdate))
    };
    private static readonly (string, string)[] simulationRoots = {
        ("Verse.Pawn_HealthTracker", "HealthTickInterval"),
        ("Verse.ImmunityHandler", "ImmunityHandlerTickInterval"),
        ("Verse.HediffSet", "HasNaturallyHealingInjury"),
        ("Verse.HediffSet", "HasTendedAndHealingInjury")
    };
    private static readonly (string, string)[] healthRoots = {
        ("Verse.Hediff", "TickInterval"),
        ("Verse.Hediff_Injury", "TickInterval"),
        ("Verse.HediffWithComps", "PostTickInterval")
    };
    private static readonly Dictionary<MethodBase, int> indices = new();
    private static readonly List<string> names = new();
    private static readonly List<string> coverage = new();
    private static readonly float[] frameMs = new float[MaxFrames];
    private static RenderTimingSession session;
    private static long started;
    private static int frames, lastFrame = -1, samples;
    private static int mainThread;
    private static string metadata;
    private const int MaxHealthGroups = 256;
    private readonly record struct HealthGroup(HediffDef Def, Type RuntimeType, MethodBase Method);
    private struct HealthTiming { internal long Calls, Elapsed, Max; }
    private readonly struct HealthToken(HealthGroup key, long started, int epoch, bool valid)
    {
        internal readonly HealthGroup Key = key;
        internal readonly long Started = started;
        internal readonly int Epoch = epoch;
        internal readonly bool Valid = valid;
    }
    private static readonly Dictionary<HealthGroup, HealthTiming> healthTimings = new();
    private static long otherHealthCalls, otherHealthTicks, healthAttributionErrors;
    // Separate declaring type gives this hook its own Harmony __state slot.
    private static class HealthAttributionHooks
    {
        internal static void BeginHealth(Hediff __instance, MethodBase __originalMethod, out HealthToken __state)
        {
            __state = default;
            if (!Active || System.Threading.Thread.CurrentThread.ManagedThreadId != mainThread) return;
            try
            {
                var key = new HealthGroup(__instance.def, __instance.GetType(), __originalMethod);
                __state = new HealthToken(key, Stopwatch.GetTimestamp(), captureEpoch, true);
            }
            catch { healthAttributionErrors++; }
        }
        internal static Exception EndHealth(Exception __exception, HealthToken __state)
        {
            if (!Active || !__state.Valid || __state.Epoch != captureEpoch) return __exception;
            long elapsed = Math.Max(0, Stopwatch.GetTimestamp() - __state.Started);
            if (!healthTimings.TryGetValue(__state.Key, out var value) && healthTimings.Count >= MaxHealthGroups)
            {
                otherHealthCalls++; otherHealthTicks += elapsed;
                return __exception;
            }
            value.Calls++; value.Elapsed += elapsed; value.Max = Math.Max(value.Max, elapsed);
            healthTimings[__state.Key] = value;
            return __exception;
        }
    }
    private sealed class MapCapture
    {
        internal AsyncTimeComp component;
        internal int firstTick;
        internal string speed;
        internal string multiplier;
        internal readonly TickTimingCounter timing = new();
    }
    private static string ReadMultiplier(AsyncTimeComp component)
    {
        try { return component.ActualRateMultiplier(component.DesiredTimeSpeed).ToString("F2"); }
        catch { return "N/A"; }
    }
    private readonly struct MapToken(MapCapture capture, int tick, long timestamp, int epoch)
    {
        internal readonly MapCapture Capture = capture;
        internal readonly int Tick = tick, Epoch = epoch;
        internal readonly long Timestamp = timestamp;
    }
    private static readonly Dictionary<int, MapCapture> mapCaptures = new();
    private static int captureEpoch, worldStart, timerStart;
    private static MultiplayerGame captureGame;
    private static MapCapture MapCaptureFor(AsyncTimeComp component)
    {
        if (component?.map == null) return null;
        int id = component.map.uniqueID;
        if (!mapCaptures.TryGetValue(id, out var capture) && mapCaptures.Count < 64)
        {
            capture = new MapCapture { component = component, firstTick = component.mapTicks, speed = component.DesiredTimeSpeed.ToString(), multiplier = ReadMultiplier(component) };
            mapCaptures.Add(id, capture);
        }
        return capture;
    }
    private static void BeginMap(AsyncTimeComp __instance, out MapToken __state)
    {
        __state = default;
        if (!Active || System.Threading.Thread.CurrentThread.ManagedThreadId != mainThread) return;
        var capture = MapCaptureFor(__instance);
        if (capture != null) __state = new MapToken(capture, __instance.mapTicks, Stopwatch.GetTimestamp(), captureEpoch);
    }
    private static Exception EndMap(Exception __exception, AsyncTimeComp __instance, MapToken __state)
    {
        if (Active && __state.Capture != null && __state.Epoch == captureEpoch)
            __state.Capture.timing.Add(__state.Tick, __instance.mapTicks, Stopwatch.GetTimestamp() - __state.Timestamp, __exception != null);
        return __exception;
    }
    public static bool Active => session?.Active == true;

    public static void Install()
    {
        if (session != null) return;
        try { InstallCore(); }
        catch (Exception e)
        {
            new Harmony(HarmonyId).UnpatchAll(HarmonyId);
            session = null; indices.Clear(); names.Clear();
            Log.Warning("[Render profiler] Unavailable; optional hooks rolled back: " + e.Message);
        }
    }
    private static void InstallCore()
    {
        mainThread = System.Threading.Thread.CurrentThread.ManagedThreadId;
        var harmony = new Harmony(HarmonyId);
        var targets = new HashSet<MethodBase>();
        foreach (var root in roots)
        {
            var type = root.Item1;
            var found = type?.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
                .Where(m => m.Name == root.Item2 && !m.IsAbstract && !m.ContainsGenericParameters).ToArray();
            if (found?.Length > 0) foreach (var method in found) targets.Add(method);
            else coverage.Add("Unavailable stage: " + root.Item1.FullName + "." + root.Item2);
        }
        foreach (var root in simulationRoots)
        {
            var type = AccessTools.TypeByName(root.Item1);
            var found = type?.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
                .Where(m => m.Name == root.Item2 && !m.IsAbstract && !m.ContainsGenericParameters).ToArray();
            if (found?.Length > 0) foreach (var method in found) targets.Add(method);
            else coverage.Add("Unavailable simulation stage: " + root.Item1 + "." + root.Item2);
        }
        foreach (var target in targets.OrderBy(m => m.DeclaringType?.FullName).ThenBy(m => m.ToString()))
        {
            if (names.Count >= MaxTargets) { coverage.Add("Target limit reached; omitted: " + target); continue; }
            int index = names.Count;
            try
            {
                indices.Add(target, index);
                harmony.Patch(target,
                    prefix: new HarmonyMethod(typeof(RenderProfiler), nameof(Begin)) { priority = Priority.First },
                    finalizer: new HarmonyMethod(typeof(RenderProfiler), nameof(End)) { priority = Priority.Last });
                names.Add(target.DeclaringType.Assembly.GetName().Name + " :: " + target.DeclaringType.FullName + "." + target);
            }
            catch (Exception e)
            {
                harmony.Unpatch(target, HarmonyPatchType.All, HarmonyId);
                indices.Remove(target); coverage.Add("Not instrumented: " + target + " (" + e.GetType().Name + ")");
            }
        }
        harmony.Patch(AccessTools.Method(typeof(AsyncTimeComp), nameof(AsyncTimeComp.Tick)),
            prefix: new HarmonyMethod(typeof(RenderProfiler), nameof(BeginMap)) { priority = Priority.First },
            finalizer: new HarmonyMethod(typeof(RenderProfiler), nameof(EndMap)) { priority = Priority.Last });
        foreach (var root in healthRoots)
        {
            var type = AccessTools.TypeByName(root.Item1);
            var target = type == null ? null : AccessTools.DeclaredMethod(type, root.Item2, new[] { typeof(int) });
            if (target == null) { coverage.Add("Unavailable health attribution stage: " + root.Item1 + "." + root.Item2); continue; }
            try
            {
                harmony.Patch(target,
                    prefix: new HarmonyMethod(typeof(HealthAttributionHooks), nameof(HealthAttributionHooks.BeginHealth)) { priority = Priority.First },
                    finalizer: new HarmonyMethod(typeof(HealthAttributionHooks), nameof(HealthAttributionHooks.EndHealth)) { priority = Priority.Last });
            }
            catch (Exception e)
            {
                harmony.Unpatch(target, HarmonyPatchType.All, HarmonyId);
                coverage.Add("Health attribution not instrumented: " + target + " (" + e.GetType().Name + ")");
            }
        }
        session = new RenderTimingSession(Math.Max(1, names.Count));
        var gui = AccessTools.Method(typeof(UIRoot_Play), "UIRootOnGUI");
        if (gui != null) harmony.Patch(gui, prefix: new HarmonyMethod(typeof(RenderProfiler), nameof(OnGui)));
        Log.Message("[Render profiler] Ready: Ctrl+Shift+F8 records 15 seconds locally; " + names.Count + " stages. Off until triggered.");
    }
    private static void Begin(MethodBase __originalMethod, out RenderTimingSession.Token __state)
    {
        __state = default;
        if (!Active || System.Threading.Thread.CurrentThread.ManagedThreadId != mainThread) return;
        if (indices.TryGetValue(__originalMethod, out int index)) __state = session.Begin(index, Stopwatch.GetTimestamp());
    }
    private static Exception End(Exception __exception, RenderTimingSession.Token __state)
    {
        if (Active && System.Threading.Thread.CurrentThread.ManagedThreadId == mainThread)
            session.End(__state, Stopwatch.GetTimestamp());
        return __exception;
    }
    public static void Start()
    {
        if (session == null || Active) return;
        frames = samples = 0; lastFrame = -1;
        mapCaptures.Clear(); healthTimings.Clear(); otherHealthCalls = otherHealthTicks = healthAttributionErrors = 0; captureEpoch++;
        captureGame = Multiplayer.game;
        worldStart = captureGame?.asyncWorldTimeComp?.worldTicks ?? 0;
        timerStart = TickPatch.Timer;
        if (captureGame?.asyncTimeComps != null)
            foreach (var component in captureGame.asyncTimeComps) MapCaptureFor(component);
        metadata = $"Architecture: {RuntimeInformation.ProcessArchitecture}\nResolution: {Screen.width}x{Screen.height}, UI scale: {Prefs.UIScale}\nGPU: {SystemInfo.graphicsDeviceName}\nVSync: {QualitySettings.vSyncCount}, target FPS: {Application.targetFrameRate}\nMap: {Find.CurrentMap?.uniqueID}, pawns on map: {Find.CurrentMap?.mapPawns.AllPawnsSpawned.Count}\nDesync tracing mode: {Multiplayer.settings?.desyncTracingMode}";
        metadata += $"\nServer tracing enabled: {captureGame?.gameComp?.logDesyncTraces == true}\nReplay: {Multiplayer.IsReplay}; catch-up at start: {TickPatch.Simulating}";
        started = Stopwatch.GetTimestamp(); session.Start();
        Log.Message("[Render profiler] Recording 15 seconds; keep the same camera and speed. Ctrl+Shift+F8 stops early.");
    }
    private static void OnGui()
    {
        var ev = Event.current;
        if (ev?.type == EventType.KeyDown && ev.control && ev.shift && ev.keyCode == KeyCode.F8)
        {
            if (Active) Stop(); else Start();
            ev.Use();
        }
        if (!Active) return;
        if (lastFrame != Time.frameCount)
        {
            lastFrame = Time.frameCount; frames++;
            if (samples < MaxFrames) frameMs[samples++] = Time.unscaledDeltaTime * 1000f;
        }
        long elapsed = Stopwatch.GetTimestamp() - started;
        if (elapsed >= Stopwatch.Frequency * 15L) Stop();
        else GUI.Label(new Rect(12f, 12f, 500f, 24f), "Rendering profile: recording (15 seconds; Ctrl+Shift+F8 to stop)");
    }
    public static string Stop()
    {
        if (!Active) return null;
        session.Stop();
        double seconds = (Stopwatch.GetTimestamp() - started) / (double)Stopwatch.Frequency;
        try
        {
            var report = new StringBuilder("RimWorld local rendering profile\n").AppendLine(metadata)
                .AppendLine($"Duration: {seconds:F2}s; observed frames: {frames}; frame samples: {samples}")
                .AppendLine("Main-thread elapsed timings (including waits), not GPU timestamps. Inclusive timings overlap; exclusive timings subtract instrumented child calls only.")
                .AppendLine("Sampling covers selected rendering and health stages, aggregated across maps, not every method. Timers add overhead; compare captures with identical settings.")
                .AppendLine($"Dropped nesting samples: {session.Dropped}");
            if (frames > samples) report.AppendLine("Frame sample cap reached; frame-time statistics cover the first " + samples + " frames only.");
            if (samples > 0)
            {
                var sorted = new float[samples]; Array.Copy(frameMs, sorted, samples); Array.Sort(sorted);
                report.AppendLine($"Frame time ms: mean={sorted.Average():F2}, median={sorted[samples / 2]:F2}, p95={sorted[(int)((samples - 1) * .95)]:F2}");
            }
            double ms = 1000d / Stopwatch.Frequency;
            bool sameGame = ReferenceEquals(captureGame, Multiplayer.game);
            report.AppendLine($"\nSame game at end: {sameGame}; catch-up at end: {TickPatch.Simulating}");
            report.AppendLine($"Network timer delta: {(long)TickPatch.Timer - timerStart}; world tick delta: {(long)(captureGame?.asyncWorldTimeComp?.worldTicks ?? worldStart) - worldStart}");
            report.AppendLine("Map tick measurements (all maps; elapsed includes waits inside that map tick; no division of total simulation cost by just the viewed map):");
            report.AppendLine("Map\tTick delta\tAchieved TPS\tTimed tick advances\tMap tick ms\tms/timed tick\tCalls\tNo advance\tResets\tExceptions\tDesired speed start -> end\tEffective multiplier start -> end");
            foreach (var item in mapCaptures.OrderBy(p => p.Key))
            {
                var value = item.Value; var timing = value.timing;
                long delta = (long)value.component.mapTicks - value.firstTick;
                double? rate = sameGame ? TickTimingCounter.Rate(value.firstTick, value.component.mapTicks, seconds) : null;
                string perTick = timing.TimePerTick.HasValue && sameGame ? (timing.TimePerTick.Value * ms).ToString("F4") : "N/A";
                report.AppendLine($"{item.Key}\t{delta}\t{(rate.HasValue ? rate.Value.ToString("F2") : "N/A")}\t{timing.AdvancedTicks}\t{timing.Elapsed * ms:F3}\t{perTick}\t{timing.Calls}\t{timing.NoAdvance}\t{timing.Resets}\t{timing.Exceptions}\t{value.speed} -> {value.component.DesiredTimeSpeed}\t{value.multiplier} -> {ReadMultiplier(value.component)}");
            }
            report.AppendLine();
            var stats = session.Snapshot();
            report.AppendLine("Calls\tExclusive ms\tInclusive ms\tExclusive ms/frame\tMax call ms\tAssembly :: Method");
            foreach (var entry in stats.Select((stat, i) => (stat, i)).OrderByDescending(x => x.stat.Exclusive))
            {
                if (entry.stat.Calls == 0) continue;
                report.AppendLine($"{entry.stat.Calls}\t{entry.stat.Exclusive * ms:F3}\t{entry.stat.Inclusive * ms:F3}\t{entry.stat.Exclusive * ms / Math.Max(1, frames):F3}\t{entry.stat.Max * ms:F3}\t{names[entry.i]}");
            }
            report.AppendLine("\nHealth attribution (inclusive; all maps; nested base/override calls overlap):");
            report.AppendLine("Calls\tInclusive ms\tMax call ms\tHediff def :: Runtime type :: Instrumented method");
            foreach (var entry in healthTimings.OrderByDescending(p => p.Value.Elapsed))
            {
                var key = entry.Key; var val = entry.Value;
                report.AppendLine($"{val.Calls}\t{val.Elapsed * ms:F3}\t{val.Max * ms:F3}\t{key.Def?.defName ?? "none"} :: {key.RuntimeType?.FullName ?? "none"} :: {key.Method?.DeclaringType?.FullName}.{key.Method?.Name}");
            }
            report.AppendLine($"Other groups beyond {MaxHealthGroups}: {otherHealthCalls} calls, {otherHealthTicks * ms:F3} ms; attribution errors: {healthAttributionErrors}");
            report.AppendLine("\nCoverage notes:");
            foreach (string note in coverage) report.AppendLine(note);
            Directory.CreateDirectory(Multiplayer.LogsDir);
            string path = Path.Combine(Multiplayer.LogsDir, "RenderProfile-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".txt");
            File.WriteAllText(path, report.ToString());
            Log.Message("[Render profiler] Saved " + path);
            return path;
        }
        catch (Exception e) { Log.Warning("[Render profiler] Could not write report: " + e.Message); return null; }
        finally { mapCaptures.Clear(); captureGame = null; }
    }
}
