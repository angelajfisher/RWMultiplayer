using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using HarmonyLib;
using Multiplayer.Client.AsyncTime;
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
        ("Verse.Map", "MapPreTick"),
        ("Verse.Map", "MapPostTick"),
        ("Verse.PathFinder", "ForceCompleteScheduledJobs"),
        ("Verse.TickList", "Tick"),
        ("RimWorld.Storyteller", "StorytellerTick"),
        ("Multiplayer.Client.ConstantTicker", "Tick"),
        ("Multiplayer.Client.AsyncTime.AsyncWorldTimeComp", "Tick"),
        ("RimWorld.Planet.World", "WorldTick"),
        ("RimWorld.Planet.WorldPawns", "WorldPawnsTick"),
        ("RimWorld.Planet.WorldObjectsHolder", "WorldObjectsHolderTick"),
        ("RimWorld.Planet.WorldComponentUtility", "WorldComponentTick"),
        ("RimWorld.Planet.WorldPathGrid", "WorldPathGridTick"),
        ("RimWorld.FactionManager", "FactionManagerTick"),
        ("RimWorld.IdeoManager", "IdeoManagerTick"),
        ("RimWorld.Ideo", "IdeoTick"),
        ("RimWorld.Ideo", "get_ColonistBelieverCountCached"),
        ("RimWorld.Ideo", "get_ObligationsActive"),
        ("RimWorld.PawnsFinder", "get_AllMapsCaravansAndTravellingTransporters_Alive"),
        ("RimWorld.Precept_Role", "Tick"),
        ("RimWorld.Precept_RoleSingle", "RecacheActivity"),
        ("RimWorld.Precept_RoleMulti", "RecacheActivity"),
        ("Verse.Pawn", "Tick"),
        ("Verse.Pawn", "TickInterval"),
        ("Verse.AI.Pawn_PathFollower", "PatherTick"),
        ("Verse.AI.Pawn_PathFollower", "TryEnterNextPathCell"),
        ("Verse.AI.Pawn_PathFollower", "SetupMoveIntoNextCell"),
        ("Verse.AI.Pawn_PathFollower", "CostToMoveIntoCell"),
        ("Verse.Pawn", "TicksPerMove"),
        ("Verse.AI.Pawn_JobTracker", "JobTrackerTick"),
        ("Verse.AI.Pawn_JobTracker", "JobTrackerTickInterval"),
        ("Verse.AI.JobDriver", "DriverTick"),
        ("Verse.AI.JobDriver", "DriverTickInterval"),
        ("Verse.AI.Pawn_MindState", "MindStateTickInterval"),
        ("RimWorld.Pawn_NeedsTracker", "NeedsTrackerTickInterval"),
        ("RimWorld.Pawn_InteractionsTracker", "InteractionsTrackerTickInterval"),
        ("Verse.Pawn_HealthTracker", "HealthTick"),
        ("Verse.Pawn_EquipmentTracker", "EquipmentTrackerTick"),
        ("Verse.Pawn_HealthTracker", "HealthTickInterval"),
        ("Verse.ImmunityHandler", "ImmunityHandlerTickInterval"),
        ("Verse.HediffSet", "HasNaturallyHealingInjury"),
        ("Verse.HediffSet", "HasTendedAndHealingInjury")
    };
    private static readonly (string, string)[] optionalRoots = {
        ("IdeologyFactionFix.ColonyScope", "Count"),
        ("IdeologyFactionFix.ColonyScope", "CountUncached"),
        ("IdeologyFactionFix.FollowerIndex", "Rebuild"),
        ("IdeologyFactionFix.FollowerIndex", "BeginMutation"),
        ("IdeologyFactionFix.FollowerIndex", "GameComponentTick")
    };
    // Event timings are call counts, not proof that an event invalidated the
    // index; UI calls, loading, nested events and non-player pawns may occur.
    private static readonly (string, string)[] followerMutationRoots = {
        ("RimWorld.Pawn_IdeoTracker", "SetIdeo"),
        ("RimWorld.Pawn_GuestTracker", "SetGuestStatus"),
        ("Verse.Pawn", "SetFaction"), ("Verse.Pawn", "Kill"),
        ("Verse.Pawn", "SpawnSetup"), ("Verse.Pawn", "DeSpawn"), ("Verse.Pawn", "Destroy"),
        ("Verse.MapPawns", "RegisterPawn"), ("Verse.MapPawns", "DeRegisterPawn"),
        ("RimWorld.Planet.Caravan", "AddPawn"), ("RimWorld.Planet.Caravan", "RemovePawn"),
        ("RimWorld.Planet.TravellingTransporters", "AddTransporter"),
        ("RimWorld.Planet.WorldObjectsHolder", "Add"), ("RimWorld.Planet.WorldObjectsHolder", "Remove"),
        ("Verse.Game", "AddMap"), ("Verse.Game", "DeinitAndRemoveMap"),
        ("RimWorld.Building_CryptosleepCasket", "TryAcceptThing"),
        ("RimWorld.Building_CryptosleepCasket", "EjectContents")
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
    private static long pauseRequestAt, pauseTotalTicks, pauseMaxTicks;
    private static int pauseApplied, pauseOverwritten;
    private static BacklogCapture backlog;
    private static ServerPacingCapture pacing;
    private static MultiplayerSession backlogSession;
    private static class PauseLatencyHooks
    {
        // Measures only from the game's input handler, not OS event arrival.
        internal static void Request(TimeVote vote)
        {
            if (!Active || vote != TimeVote.Paused || Multiplayer.game?.gameComp?.IsLowestWins != true || Multiplayer.IsReplay) return;
            if (pauseRequestAt != 0) pauseOverwritten++;
            pauseRequestAt = Stopwatch.GetTimestamp();
        }
        internal static void Applied(ScheduledCommand cmd)
        {
            if (!Active || pauseRequestAt == 0 || Multiplayer.session == null || cmd == null ||
                cmd.playerId != Multiplayer.session.playerId || cmd.data == null || cmd.data.Length < 5 || cmd.data[0] != (byte)TimeVote.Paused) return;
            long elapsed = Math.Max(0, Stopwatch.GetTimestamp() - pauseRequestAt);
            pauseApplied++; pauseTotalTicks += elapsed; pauseMaxTicks = Math.Max(pauseMaxTicks, elapsed); pauseRequestAt = 0;
        }
    }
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
    public static bool IsCaptureMainThread => System.Threading.Thread.CurrentThread.ManagedThreadId == mainThread;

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
        var followerStages = AccessTools.TypeByName("IdeologyFactionFix.FollowerIndex") != null ? followerMutationRoots : Array.Empty<(string, string)>();
        foreach (var root in optionalRoots.Concat(followerStages))
        {
            var type = AccessTools.TypeByName(root.Item1);
            if (type == null) { coverage.Add("Optional mod stage not loaded: " + root.Item1); continue; }
            var found = type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
                .Where(m => m.Name == root.Item2 && !m.IsAbstract && !m.ContainsGenericParameters).ToArray();
            if (found.Length > 0) foreach (var method in found) targets.Add(method);
            else coverage.Add("Optional mod stage not found: " + root.Item1 + "." + root.Item2);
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
        var sendVote = AccessTools.DeclaredMethod(typeof(TimeControlPatch), "SendTimeVote", new[] { typeof(TimeVote) });
        var applyVote = AccessTools.DeclaredMethod(typeof(AsyncWorldTimeComp), "HandleTimeVote");
        if (sendVote != null && applyVote != null)
        {
            try
            {
                harmony.Patch(sendVote, prefix: new HarmonyMethod(typeof(PauseLatencyHooks), nameof(PauseLatencyHooks.Request)));
                harmony.Patch(applyVote, postfix: new HarmonyMethod(typeof(PauseLatencyHooks), nameof(PauseLatencyHooks.Applied)));
            }
            catch (Exception e)
            {
                harmony.Unpatch(sendVote, HarmonyPatchType.All, HarmonyId);
                harmony.Unpatch(applyVote, HarmonyPatchType.All, HarmonyId);
                coverage.Add("Pause-command timing unavailable: " + e.GetType().Name);
            }
        }
        else coverage.Add("Pause-command timing unavailable: vote methods missing");
        foreach (var hook in new[] {
            (target: AccessTools.Method(typeof(ResourceReadout), nameof(ResourceReadout.ResourceReadoutOnGUI)), method: nameof(UiContextProfiler.ResourceReadout), postfix: false),
            (target: AccessTools.Method(typeof(GizmoGridDrawer), nameof(GizmoGridDrawer.DrawGizmoGrid)), method: nameof(UiContextProfiler.Gizmos), postfix: false),
            (target: AccessTools.Method(typeof(Alert_LowFood), nameof(Alert_LowFood.GetReport)), method: nameof(UiContextProfiler.LowFood), postfix: true)
        })
        {
            if (hook.target == null) { coverage.Add("UI context hook unavailable: " + hook.method); continue; }
            try
            {
                var method = new HarmonyMethod(typeof(UiContextProfiler), hook.method);
                if (hook.postfix) harmony.Patch(hook.target, postfix: method);
                else harmony.Patch(hook.target, prefix: method);
            }
            catch (Exception e) { coverage.Add("UI context hook failed: " + hook.method + " (" + e.GetType().Name + ")"); }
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
        mapCaptures.Clear(); healthTimings.Clear(); otherHealthCalls = otherHealthTicks = healthAttributionErrors = 0;
        pauseRequestAt = pauseTotalTicks = pauseMaxTicks = 0; pauseApplied = pauseOverwritten = 0; captureEpoch++;
        captureGame = Multiplayer.game;
        backlog = new BacklogCapture(); pacing = new ServerPacingCapture(); backlogSession = Multiplayer.session;
        worldStart = captureGame?.asyncWorldTimeComp?.worldTicks ?? 0;
        timerStart = TickPatch.Timer;
        if (captureGame?.asyncTimeComps != null)
            foreach (var component in captureGame.asyncTimeComps) MapCaptureFor(component);
        metadata = $"Architecture: {RuntimeInformation.ProcessArchitecture}\nResolution: {Screen.width}x{Screen.height}, UI scale: {Prefs.UIScale}\nGPU: {SystemInfo.graphicsDeviceName}\nVSync: {QualitySettings.vSyncCount}, target FPS: {Application.targetFrameRate}\nMap: {Find.CurrentMap?.uniqueID}, pawns on map: {Find.CurrentMap?.mapPawns.AllPawnsSpawned.Count}\nDesync tracing mode: {Multiplayer.settings?.desyncTracingMode}";
        metadata += $"\nServer tracing enabled: {captureGame?.gameComp?.logDesyncTraces == true}\nReplay: {Multiplayer.IsReplay}; catch-up at start: {TickPatch.Simulating}";
        started = Stopwatch.GetTimestamp(); session.Start(); UiContextProfiler.Start(started);
        SampleBacklog(started);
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
        UiContextProfiler.GuiRoot();
        if (lastFrame != Time.frameCount)
        {
            lastFrame = Time.frameCount; frames++;
            if (samples < MaxFrames) frameMs[samples++] = Time.unscaledDeltaTime * 1000f;
            SampleBacklog(Stopwatch.GetTimestamp());
        }
        long elapsed = Stopwatch.GetTimestamp() - started;
        if (elapsed >= Stopwatch.Frequency * 15L) Stop();
        else GUI.Label(new Rect(12f, 12f, 500f, 24f), "Rendering profile: recording (15 seconds; Ctrl+Shift+F8 to stop)");
    }
    private static void SampleBacklog(long timestamp)
    {
        double now = timestamp / (double)Stopwatch.Frequency;
        if (backlogSession != null && ReferenceEquals(backlogSession, Multiplayer.session) &&
            ReferenceEquals(captureGame, Multiplayer.game) && !Multiplayer.IsReplay)
        {
            backlog.Sample(TickPatch.tickUntil - TickPatch.Timer, now);
            pacing.Sample(TickPatch.serverTimePerTick, now);
        }
        else { backlog.End(now); pacing.End(now); }
    }
    public static string Stop()
    {
        if (!Active) return null;
        long finished = Stopwatch.GetTimestamp();
        SampleBacklog(finished); backlog.End(finished / (double)Stopwatch.Frequency); pacing.End(finished / (double)Stopwatch.Frequency);
        session.Stop();
        double seconds = (finished - started) / (double)Stopwatch.Frequency;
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
            report.AppendLine($"Pause-vote timing (game input handler to local command execution; LowestWins only): applied={pauseApplied}, average ms={(pauseApplied == 0 ? "N/A" : (pauseTotalTicks * ms / pauseApplied).ToString("F2"))}, max ms={(pauseApplied == 0 ? "N/A" : (pauseMaxTicks * ms).ToString("F2"))}, pending={(pauseRequestAt != 0)}, overwritten={pauseOverwritten}. Does not include OS input delivery or prove the game actually paused.");
            if (backlog.Count == 0) report.AppendLine("Client clock backlog: unavailable (no active multiplayer session or replay).");
            else
            {
                double observed = backlog.Seconds;
                string Percent(double value) => observed > 0 ? (100 * value / observed).ToString("F1") + "%" : "N/A";
                report.AppendLine($"Client clock backlog (server-available minus processed clock steps): start={backlog.First}, end={backlog.Last}, min={backlog.Min}, max={backlog.Max}, time-weighted mean={(observed > 0 ? (backlog.WeightedSteps / observed).ToString("F1") : "N/A")}; samples={backlog.Count}, observed={observed:F2}s.");
                report.AppendLine($"Estimated observed time at >=7 steps: {Percent(backlog.SecondsAt7)}; >=40: {Percent(backlog.SecondsAt40)}; >90: {Percent(backlog.SecondsAt90)}. Frame-sampled; values held between samples, so stalls and network updates can obscure the true history. A small buffer is normal; steps are not map ticks or milliseconds. Server slowdown also depends on other players and server-side estimates.");
            }
            if (pacing.Count == 0) report.AppendLine("Server-reported base pacing: unavailable (no valid server timing received during capture).");
            else report.AppendLine($"Server-reported base pacing (milliseconds per multiplayer clock step): start={pacing.First:F2}, end={pacing.Last:F2}, min={pacing.Min:F2}, max={pacing.Max:F2}, time-weighted mean={(pacing.Seconds > 0 ? (pacing.WeightedMilliseconds / pacing.Seconds).ToString("F2") : "N/A")}; samples={pacing.Count}, observed={pacing.Seconds:F2}s. Frame-sampled; excludes the server's additional backlog slowdown or freezes and client-side pacing adjustments; not map TPS.");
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
            report.AppendLine("Follower-index mutation event calls include UI/loading, nested events and non-player pawns; they are not counts of successful invalidations.");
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
            UiContextProfiler.Append(report);
            report.AppendLine("\nCoverage notes:");
            foreach (string note in coverage) report.AppendLine(note);
            Directory.CreateDirectory(Multiplayer.LogsDir);
            string path = Path.Combine(Multiplayer.LogsDir, "RenderProfile-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".txt");
            File.WriteAllText(path, report.ToString());
            Log.Message("[Render profiler] Saved " + path);
            return path;
        }
        catch (Exception e) { Log.Warning("[Render profiler] Could not write report: " + e.Message); return null; }
        finally { UiContextProfiler.Clear(); mapCaptures.Clear(); captureGame = null; backlogSession = null; }
    }
}
