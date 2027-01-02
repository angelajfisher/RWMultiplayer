using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq.Expressions;
using System.Text;
using HarmonyLib;
using Multiplayer.Client;
using RimWorld;
using Verse;
using Verse.AI;
using MP = Multiplayer.Client.Multiplayer;

namespace PerformanceOptimizerMultiplayerFix;

// Local-only, opt-in diagnostics that answer one question per candidate: is it worth optimizing, and is
// Performance Optimizer's current cache ever wrong? Nothing here may change simulation state:
//  * IsForbidden and Frame.WorkToBuild: on a Performance Optimizer cache HIT the true value is recomputed
//    (RNG state saved/restored around it) and compared with the cached one. Sampling depends only on
//    (tick, entity ids), never on timing or per-peer call counts. Pawns whose forbid check can lazily
//    rebuild regions (HostFaction != null) are skipped.
//  * Hostility response and Plant.TickLong: timing and counters only. Re-running TryGiveJob would consume
//    job ids and RNG, so it is never shadow-executed. In multiplayer the existing bypasses already run both
//    originals on every call, so the measured cost is the cost an optimization could remove.
// Always on, on every machine that runs this mod. Results go to <MpLogs>/PoShadow-<timestamp>.log, which is
// created lazily on the first multiplayer simulation data (single-player and menu sessions write nothing);
// only the newest MaxLogFiles logs are kept.
internal static class ShadowVerify
{
    const string Owner = "angelajfisher.performanceoptimizer.shadow";
    const int MaxLogFiles = 20;
    const int MaxDetailLines = 300;
    const int MaxTrackedIds = 50000;
    const long MaxLogBytes = 16L * 1024 * 1024;
    static readonly long ReportIntervalStamps = 30 * Stopwatch.Frequency;

    internal static bool Active { get; private set; }
    internal static string LogPath { get; private set; }

    static StreamWriter writer;
    static bool writerFailed;
    static readonly object gate = new object();
    static readonly List<string> pendingLines = new List<string>();
    static long startStamp = Stopwatch.GetTimestamp(), lastReportStamp, bytesWritten;
    static int detailLines, internalErrors, reportCountdown, mirroredLines;

    // ---- shared helpers -------------------------------------------------------------------------------

    static bool SimMain => MP.Client != null && !MP.InInterface && UnityData.IsInMainThread;
    static double Ms(long stamps) => stamps * 1000.0 / Stopwatch.Frequency;
    static double Pct(double part, double whole) => whole > 0 ? 100.0 * part / whole : 0;
    static int Tick => Current.Game?.tickManager?.TicksGame ?? -1;

    // Deterministic: depends only on game tick and entity ids.
    static bool Sampled(int tick, int a, int b, uint mask)
    {
        unchecked { return (((uint)tick * 2654435761u) ^ ((uint)a * 40503u) ^ (uint)b) % (mask + 1) == 0; }
    }

    static void Track(HashSet<int> set, int id) { if (set.Count < MaxTrackedIds) set.Add(id); }

    // Opens the log on first real data and flushes the install-time lines buffered before it.
    static string Role()
    {
        try { return global::Multiplayer.API.MP.IsHosting ? "host" : "client"; }
        catch { return "unknown"; }
    }

    static void EnsureWriter()
    {
        string opened = null, failed = null;
        lock (gate)
        {
            if (writer != null || writerFailed) return;
            try
            {
                var dir = MP.LogsDir;
                var old = Directory.GetFiles(dir, "PoShadow-*.log");
                Array.Sort(old, StringComparer.Ordinal);
                for (int i = 0; i < old.Length - (MaxLogFiles - 1); i++)
                    try { File.Delete(old[i]); } catch { }

                LogPath = Path.Combine(dir, "PoShadow-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".log");
                writer = new StreamWriter(new FileStream(LogPath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite)) { AutoFlush = true };
                var header = $"HEADER addon={typeof(ShadowVerify).Assembly.GetName().Version} rimworld={VersionControl.CurrentVersionString} " +
                             $"role={Role()} machine-local-time={DateTime.Now:yyyy-MM-dd HH:mm:ss}";
                writer.WriteLine(header);
                bytesWritten += header.Length + 1;
                foreach (var line in pendingLines) { writer.WriteLine(line); bytesWritten += line.Length + 1; }
                pendingLines.Clear();
                opened = LogPath;
            }
            catch (Exception e)
            {
                writerFailed = true;
                failed = e.Message;
            }
        }
        // Outside the lock: the game's log lock is taken by Log.*, and Mirror takes ours while holding it.
        if (opened != null) Log.Message("[PO Shadow] Multiplayer session detected; writing diagnostics to " + opened);
        if (failed != null) Log.Warning("[PO Shadow] Could not open the diagnostics log (diagnostics continue unlogged): " + failed);
    }

    static void Write(string line, bool detail = false)
    {
        try
        {
            lock (gate)   // Log messages can arrive from any thread
            {
                if (bytesWritten > MaxLogBytes) return;
                if (detail && detailLines >= MaxDetailLines) return;
                var text = $"[+{(Stopwatch.GetTimestamp() - startStamp) / Stopwatch.Frequency}s tick={Tick}] {line}";
                if (detail) { detailLines++; EnsureWriter(); }
                if (writer == null)
                {
                    if (!writerFailed && pendingLines.Count < 800) pendingLines.Add(text);
                    return;
                }
                writer.WriteLine(text);
                bytesWritten += text.Length + 1;
            }
        }
        catch { /* diagnostics must never throw into the game */ }
    }

    // ---- Player.log mirroring ---------------------------------------------------------------------------
    // Copies the lines relevant to this analysis from the game's log into the PoShadow log, so one file is
    // enough (Player.log rotates on every restart). Patched at the very start of this mod's constructor and
    // backfilled from the game's in-memory message queue so Performance Optimizer's own startup lines are kept.

    const int MaxMirroredLines = 600;
    static readonly string[] MirrorPatterns =
    {
        "[PO Shadow]", "[PO Multiplayer Compatibility]", "PerformanceOptimizer", "Performance Optimizer",
        "[Join point timing]", "Rendering resumed after", "interface cache", "Multiplayer version",
        // Multiplayer's actual desync-time messages (not the startup tracing banners, nor other addons' names).
        "Desync info writing", "writing desync info", "replay for desync", "about to desync", "desync stack could not"
    };
    [ThreadStatic] static bool mirroring;
    static bool mirrorStarted;

    internal static void StartLogMirror()
    {
        if (mirrorStarted) return;
        mirrorStarted = true;
        try
        {
            var h = new Harmony(Owner + ".logmirror");
            var enqueue = AccessTools.Method(typeof(LogMessageQueue), nameof(LogMessageQueue.Enqueue), new[] { typeof(LogMessage) })
                ?? throw new MissingMethodException("LogMessageQueue.Enqueue(LogMessage) not found");
            // Backfill first so earlier startup lines come before live ones.
            try { foreach (var m in new List<LogMessage>(Log.Messages)) Mirror(m); } catch { }
            h.Patch(enqueue, postfix: new HarmonyMethod(typeof(ShadowVerify), nameof(MirrorPostfix)) { priority = Priority.Last });
        }
        catch (Exception e)
        {
            Log.Warning("[PO Shadow] Could not mirror Player.log lines into the diagnostics log: " + e.Message);
        }
    }

    static void MirrorPostfix(LogMessage msg) => Mirror(msg);

    static void Mirror(LogMessage msg)
    {
        if (mirroring || msg == null) return;
        try
        {
            var text = msg.text;
            if (string.IsNullOrEmpty(text)) return;
            bool hit = false;
            for (int i = 0; !hit && i < MirrorPatterns.Length; i++)
                hit = text.IndexOf(MirrorPatterns[i], StringComparison.Ordinal) >= 0;
            if (!hit || mirroredLines >= MaxMirroredLines) return;
            mirroring = true;
            mirroredLines++;
            if (text.Length > 1500) text = text.Substring(0, 1500) + "...";
            var level = msg.type == LogMessageType.Error ? "ERROR" : msg.type == LogMessageType.Warning ? "WARN" : "INFO";
            if (msg.type == LogMessageType.Error)
            {
                // Just the top of the stack: enough to tell which patch threw.
                var stack = msg.StackTrace;
                if (!string.IsNullOrEmpty(stack))
                {
                    var lines = stack.Split('\n');
                    text += " | stack: " + string.Join(" <- ", lines, 0, Math.Min(4, lines.Length)).Replace("\r", "");
                }
            }
            Write($"PLAYERLOG {level} x{msg.repeats}: {text}");
        }
        catch { }
        finally { mirroring = false; }
    }

    static void InternalError(string where, Exception e)
    {
        if (internalErrors++ == 0)
            Log.Warning("[PO Shadow] internal error in " + where + " (further errors only counted): " + e);
    }

    // ---- statistics -----------------------------------------------------------------------------------

    static class S
    {
        public static long ticks, tickStamps;

        public static long ifCalls, ifActive, ifHits, ifSampled, ifSkipHost, ifMismatch, ifCtFf, ifCfFt, ifExc, ifFreshStamps;
        public static readonly HashSet<int> ifPawns = new HashSet<int>();

        public static long wCalls, wHits, wSampled, wMismatch, wExc, wFreshStamps;
        public static readonly HashSet<int> wFrames = new HashSet<int>();

        public static long hCalls, hStamps, hNonNull;
        public static readonly long[] hModeCalls = new long[4], hModeStamps = new long[4], hModeNonNull = new long[4];
        public static readonly HashSet<int> hPawns = new HashSet<int>();

        public static long pElCalls, pElStamps, pOtherCalls, pOtherStamps;
    }

    // ---- install --------------------------------------------------------------------------------------

    internal static void Install()
    {
        lastReportStamp = Stopwatch.GetTimestamp();
        Active = true;
        Write("PO shadow-verify diagnostics started. Cached-vs-fresh checks only run on Performance Optimizer cache hits; " +
              "hostility and plant TickLong are timed, never re-executed.");
        Log.Message("[PO Shadow] Diagnostics installed (local-only, multiplayer simulation only; log is created when a multiplayer session ticks).");

        Component("baseline", BaselineHooks.Install);
        Component("isforbidden", IsForbiddenShadow.Install);
        Component("worktobuild", WorkToBuildShadow.Install);
        Component("hostility", HostilityTiming.Install);
        Component("planttick", PlantTiming.Install);
    }

    static void Component(string name, Action<Harmony> install)
    {
        var h = new Harmony(Owner + "." + name);
        try { install(h); }
        catch (Exception e)
        {
            h.UnpatchAll(h.Id);
            Write("component " + name + " FAILED to install (rolled back): " + e.Message);
            Log.Error("[PO Shadow] " + name + " diagnostics unavailable (rolled back): " + e);
        }
    }

    static void LogPatchOwners(string label, System.Reflection.MethodBase target)
    {
        var info = Harmony.GetPatchInfo(target);
        if (info == null) { Write(label + " patch owners: none"); return; }
        string Owners(IEnumerable<Patch> ps)
        {
            var sb = new StringBuilder();
            foreach (var p in ps) sb.Append(p.owner).Append(':').Append(p.PatchMethod.DeclaringType?.Name).Append(' ');
            return sb.ToString().Trim();
        }
        Write($"{label} patch owners: prefixes=[{Owners(info.Prefixes)}] postfixes=[{Owners(info.Postfixes)}] " +
              $"transpilers=[{Owners(info.Transpilers)}] finalizers=[{Owners(info.Finalizers)}]");
    }

    // ---- baseline + periodic report --------------------------------------------------------------------

    static class BaselineHooks
    {
        public static void Install(Harmony h)
        {
            var doTick = AccessTools.Method(typeof(TickPatch), nameof(TickPatch.DoTick))
                ?? throw new MissingMethodException("TickPatch.DoTick not found");
            h.Patch(doTick,
                prefix: new HarmonyMethod(typeof(BaselineHooks), nameof(Pre)) { priority = Priority.First },
                postfix: new HarmonyMethod(typeof(BaselineHooks), nameof(Post)) { priority = Priority.Last });
        }

        static void Pre(out long __state) => __state = Stopwatch.GetTimestamp();

        static void Post(long __state, ref bool worked)
        {
            try
            {
                if (!worked) return;
                S.ticks++;
                S.tickStamps += Stopwatch.GetTimestamp() - __state;
                if (++reportCountdown < 500) return;
                reportCountdown = 0;
                var now = Stopwatch.GetTimestamp();
                if (now - lastReportStamp < ReportIntervalStamps) return;
                lastReportStamp = now;
                Report();
            }
            catch (Exception e) { InternalError("baseline", e); }
        }
    }

    // Process and GC counters, to show what grows when a session slows down. Read-only and local; touches no game state.
    // heap = managed heap now; alloc = cumulative bytes allocated; gcN = collection counts per generation;
    // pauseMs = cumulative time the runtime paused threads for GC; rss = process working set; commit = GC-committed bytes.
    static void WriteMemory()
    {
        try
        {
            var info = GC.GetGCMemoryInfo();
            const double mb = 1024.0 * 1024.0;
            Write($"MEMORY heapMB={GC.GetTotalMemory(false) / mb:F0} allocMB={GC.GetTotalAllocatedBytes(false) / mb:F0} " +
                  $"gc0={GC.CollectionCount(0)} gc1={GC.CollectionCount(1)} gc2={GC.CollectionCount(2)} " +
                  $"pauseMs={GC.GetTotalPauseDuration().TotalMilliseconds:F0} lastPausePct={info.PauseTimePercentage:F1} " +
                  $"fragMB={info.FragmentedBytes / mb:F0} commitMB={info.TotalCommittedBytes / mb:F0} rssMB={Environment.WorkingSet / mb:F0} " +
                  $"things={ThingCount()} pawns={PawnCount()}");
        }
        catch (Exception e) { InternalError("memory", e); }
    }

    static int ThingCount()
    {
        int n = 0;
        foreach (var map in Find.Maps) n += map.listerThings.AllThings.Count;
        return n;
    }

    static int PawnCount()
    {
        int n = 0;
        foreach (var map in Find.Maps) n += map.mapPawns.AllPawnsSpawnedCount;
        return n;
    }

    static void Report()
    {
        EnsureWriter();
        double tickMs = Ms(S.tickStamps);
        Write($"BASELINE role={Role()} ticks={S.ticks} tickMs={tickMs:F1} avgTickMs={(S.ticks > 0 ? tickMs / S.ticks : 0):F3} internalErrors={internalErrors}");
        WriteMemory();

        if (S.ifCalls > 0 || S.ifHits > 0)
        {
            double freshUs = S.ifSampled > 0 ? Ms(S.ifFreshStamps) * 1000.0 / S.ifSampled : 0;
            double est = S.ifHits * freshUs / 1000.0;
            Write($"ISFORBIDDEN calls={S.ifCalls} cacheActive={S.ifActive} hits={S.ifHits} hitRate={Pct(S.ifHits, S.ifActive):F1}% " +
                  $"sampled={S.ifSampled} skippedHostFaction={S.ifSkipHost} mismatches={S.ifMismatch} " +
                  $"(cachedTrue/freshFalse={S.ifCtFf} cachedFalse/freshTrue={S.ifCfFt}) shadowExceptions={S.ifExc} " +
                  $"freshAvgUs={freshUs:F2} estMsIfUncached={est:F1} shareOfTickTime={Pct(est, tickMs):F2}% distinctPawns={S.ifPawns.Count}");
        }

        if (S.wCalls > 0 || S.wHits > 0)
        {
            double freshUs = S.wSampled > 0 ? Ms(S.wFreshStamps) * 1000.0 / S.wSampled : 0;
            double est = S.wHits * freshUs / 1000.0;
            Write($"WORKTOBUILD calls={S.wCalls} hits={S.wHits} hitRate={Pct(S.wHits, S.wCalls):F1}% sampled={S.wSampled} " +
                  $"mismatches={S.wMismatch} shadowExceptions={S.wExc} freshAvgUs={freshUs:F2} estMsIfUncached={est:F1} " +
                  $"shareOfTickTime={Pct(est, tickMs):F2}% distinctFrames={S.wFrames.Count}");
        }

        if (S.hCalls > 0)
        {
            var sb = new StringBuilder();
            for (int m = 0; m < 4; m++)
                if (S.hModeCalls[m] > 0)
                    sb.Append($" {(m == 3 ? "NoSettings" : ((HostilityResponseMode)m).ToString())}[calls={S.hModeCalls[m]} ms={Ms(S.hModeStamps[m]):F1} jobs={S.hModeNonNull[m]}]");
            Write($"HOSTILITY calls={S.hCalls} totalMs={Ms(S.hStamps):F1} shareOfTickTime={Pct(Ms(S.hStamps), tickMs):F2}% " +
                  $"nonNullJobs={S.hNonNull} distinctPawns={S.hPawns.Count} by mode:{sb}");
        }

        if (S.pElCalls + S.pOtherCalls > 0)
        {
            double elMs = Ms(S.pElStamps);
            Write($"PLANTTICK throttleEligible[calls={S.pElCalls} ms={elMs:F1} share={Pct(elMs, tickMs):F2}%] " +
                  $"other[calls={S.pOtherCalls} ms={Ms(S.pOtherStamps):F1} share={Pct(Ms(S.pOtherStamps), tickMs):F2}%] " +
                  $"estMsSavedIfRunOneInThree={elMs * 2 / 3:F1} ({Pct(elMs * 2 / 3, tickMs):F2}% of tick time)");
        }
    }

    // ---- IsForbidden -----------------------------------------------------------------------------------

    static class IsForbiddenShadow
    {
        struct Pending { public bool valid, active, hit; }
        [ThreadStatic] static bool inShadow;
        [ThreadStatic] static Pending pending;
        static Func<bool> cacheActive;
        static System.Reflection.FieldInfo cachedResultsField;

        public static void Install(Harmony h)
        {
            var po = AccessTools.TypeByName("PerformanceOptimizer.Optimization_ForbidUtility_IsForbidden");
            if (po == null) { Write("ISFORBIDDEN: Performance Optimizer hook not present; nothing to verify."); return; }
            var pre = AccessTools.DeclaredMethod(po, "Prefix");
            var post = AccessTools.DeclaredMethod(po, "Postfix");
            var flag = AccessTools.Field(po, "checkCurrentToilEndOrFailIsRunning");
            cachedResultsField = AccessTools.Field(po, "cachedResults");
            var target = AccessTools.Method(typeof(ForbidUtility), nameof(ForbidUtility.IsForbidden), new[] { typeof(Thing), typeof(Pawn) });
            if (pre == null || post == null || flag == null || cachedResultsField == null || target == null || pre.ReturnType != typeof(bool))
                throw new MissingMethodException("IsForbidden cache hooks changed");
            var p = pre.GetParameters();
            if (p.Length != 4 || p[0].ParameterType != typeof(Thing) || p[1].ParameterType != typeof(Pawn) || !p[2].IsOut)
                throw new InvalidOperationException("IsForbidden cache hook signature changed");
            cacheActive = Expression.Lambda<Func<bool>>(Expression.Field(null, flag)).Compile();

            h.Patch(pre,
                prefix: new HarmonyMethod(typeof(IsForbiddenShadow), nameof(BypassPrefix)) { priority = Priority.First },
                postfix: new HarmonyMethod(typeof(IsForbiddenShadow), nameof(HitPostfix)) { priority = Priority.Last });
            h.Patch(post, prefix: new HarmonyMethod(typeof(IsForbiddenShadow), nameof(BypassPostfix)) { priority = Priority.First });
            // Patch the target last so its wrapper is rebuilt after the optimizer hooks were changed.
            h.Patch(target, finalizer: new HarmonyMethod(typeof(IsForbiddenShadow), nameof(Final)) { priority = Priority.Last });
            LogPatchOwners("ForbidUtility.IsForbidden(Thing,Pawn)", target);
            Write("ISFORBIDDEN shadow-verify installed.");
        }

        // While recomputing the true value, make the optimizer run the original (true = run original).
        static bool BypassPrefix(ref bool __result)
        {
            if (!inShadow) return true;
            __result = true;
            return false;
        }
        static bool BypassPostfix() => !inShadow;

        // __result here is the optimizer Prefix's return value: false = value served from its cache.
        static void HitPostfix(bool __result)
        {
            if (inShadow) return;
            try
            {
                if (!SimMain) { pending = default; return; }
                pending = new Pending { valid = true, active = cacheActive(), hit = !__result };
            }
            catch (Exception e) { pending = default; InternalError("isforbidden-hit", e); }
        }

        static void Final(Thing t, Pawn pawn, bool __result, Exception __exception)
        {
            if (inShadow) return;
            var pend = pending;
            pending = default;
            try
            {
                if (!pend.valid || __exception != null || t == null || pawn == null) return;
                S.ifCalls++;
                if (!pend.active) return;
                S.ifActive++;
                if (!pend.hit) return;
                S.ifHits++;
                int tick = Tick;
                if (!Sampled(tick, pawn.thingIDNumber, t.thingIDNumber, 7)) return;
                if (pawn.HostFaction != null) { S.ifSkipHost++; return; }

                bool fresh;
                long start = Stopwatch.GetTimestamp();
                inShadow = true;
                Rand.PushState();
                try { fresh = ForbidUtility.IsForbidden(t, pawn); }
                catch (Exception e) { S.ifExc++; InternalError("isforbidden-fresh", e); return; }
                finally { Rand.PopState(); inShadow = false; }
                S.ifFreshStamps += Stopwatch.GetTimestamp() - start;
                S.ifSampled++;
                Track(S.ifPawns, pawn.thingIDNumber);

                if (fresh == __result) return;
                S.ifMismatch++;
                if (__result) S.ifCtFf++; else S.ifCfFt++;
                Write($"MISMATCH IsForbidden map={pawn.MapHeld?.uniqueID ?? -1} pawn=#{pawn.thingIDNumber}({pawn.def?.defName}) " +
                      $"thing=#{t.thingIDNumber}({t.def?.defName}) cached={__result} fresh={fresh} {PoEntry(pawn, t, tick)}", detail: true);
            }
            catch (Exception e) { inShadow = false; InternalError("isforbidden-final", e); }
        }

        static string PoEntry(Pawn pawn, Thing t, int tick)
        {
            try
            {
                var outer = cachedResultsField.GetValue(null) as IDictionary;
                if (outer == null || !outer.Contains(pawn.thingIDNumber)) return "poEntry=none";
                var inner = outer[pawn.thingIDNumber] as IDictionary;
                if (inner == null || !inner.Contains(t)) return "poEntry=none";
                var entry = inner[t];
                var refresh = (int)AccessTools.Field(entry.GetType(), "refreshTick").GetValue(entry);
                return $"poRefreshTick={refresh} ticksUntilExpiry={refresh - tick}";
            }
            catch { return "poEntry=unreadable"; }
        }
    }

    // ---- Frame.WorkToBuild -----------------------------------------------------------------------------

    static class WorkToBuildShadow
    {
        [ThreadStatic] static bool inShadow;
        [ThreadStatic] static bool pendingValid, pendingHit;

        public static void Install(Harmony h)
        {
            var po = AccessTools.TypeByName("PerformanceOptimizer.Optimization_Frame_WorkToBuild");
            if (po == null) { Write("WORKTOBUILD: Performance Optimizer hook not present; nothing to verify."); return; }
            var pre = AccessTools.DeclaredMethod(po, "Prefix");
            var post = AccessTools.DeclaredMethod(po, "Postfix");
            var target = AccessTools.PropertyGetter(typeof(Frame), nameof(Frame.WorkToBuild));
            if (pre == null || post == null || target == null || pre.ReturnType != typeof(bool))
                throw new MissingMethodException("WorkToBuild cache hooks changed");
            var p = pre.GetParameters();
            if (p.Length != 3 || p[0].ParameterType != typeof(Frame) || !p[1].IsOut)
                throw new InvalidOperationException("WorkToBuild cache hook signature changed");

            h.Patch(pre,
                prefix: new HarmonyMethod(typeof(WorkToBuildShadow), nameof(BypassPrefix)) { priority = Priority.First },
                postfix: new HarmonyMethod(typeof(WorkToBuildShadow), nameof(HitPostfix)) { priority = Priority.Last });
            h.Patch(post, prefix: new HarmonyMethod(typeof(WorkToBuildShadow), nameof(BypassPostfix)) { priority = Priority.First });
            h.Patch(target, finalizer: new HarmonyMethod(typeof(WorkToBuildShadow), nameof(Final)) { priority = Priority.Last });
            LogPatchOwners("Frame.WorkToBuild", target);
            Write("WORKTOBUILD shadow-verify installed.");
        }

        static bool BypassPrefix(ref bool __result)
        {
            if (!inShadow) return true;
            __result = true;
            return false;
        }
        static bool BypassPostfix() => !inShadow;

        static void HitPostfix(bool __result)
        {
            if (inShadow) return;
            pendingValid = SimMain;
            pendingHit = pendingValid && !__result;
        }

        static void Final(Frame __instance, float __result, Exception __exception)
        {
            if (inShadow) return;
            bool valid = pendingValid, hit = pendingHit;
            pendingValid = pendingHit = false;
            try
            {
                if (!valid || __exception != null || __instance == null) return;
                S.wCalls++;
                if (!hit) return;
                S.wHits++;
                int tick = Tick;
                if (!Sampled(tick, __instance.thingIDNumber, 17, 3)) return;

                float fresh;
                long start = Stopwatch.GetTimestamp();
                inShadow = true;
                Rand.PushState();
                try { fresh = __instance.WorkToBuild; }
                catch (Exception e) { S.wExc++; InternalError("worktobuild-fresh", e); return; }
                finally { Rand.PopState(); inShadow = false; }
                S.wFreshStamps += Stopwatch.GetTimestamp() - start;
                S.wSampled++;
                Track(S.wFrames, __instance.thingIDNumber);

                if (BitConverter.SingleToInt32Bits(fresh) == BitConverter.SingleToInt32Bits(__result)) return;
                S.wMismatch++;
                Write($"MISMATCH Frame.WorkToBuild map={__instance.MapHeld?.uniqueID ?? -1} frame=#{__instance.thingIDNumber}" +
                      $"({__instance.def?.defName}) stuff={__instance.Stuff?.defName ?? "none"} cached={__result:R} fresh={fresh:R}", detail: true);
            }
            catch (Exception e) { inShadow = false; InternalError("worktobuild-final", e); }
        }
    }

    // ---- hostility response (timing only) --------------------------------------------------------------

    static class HostilityTiming
    {
        public static void Install(Harmony h)
        {
            var target = AccessTools.DeclaredMethod(typeof(JobGiver_ConfigurableHostilityResponse), "TryGiveJob", new[] { typeof(Pawn) })
                ?? throw new MissingMethodException("TryGiveJob not found");
            h.Patch(target,
                prefix: new HarmonyMethod(typeof(HostilityTiming), nameof(Pre)) { priority = Priority.First },
                finalizer: new HarmonyMethod(typeof(HostilityTiming), nameof(Final)) { priority = Priority.Last });
            LogPatchOwners("JobGiver_ConfigurableHostilityResponse.TryGiveJob", target);
            Write("HOSTILITY timing installed (never re-executes TryGiveJob).");
        }

        static void Pre(out long __state) => __state = Stopwatch.GetTimestamp();

        static void Final(Pawn pawn, Job __result, long __state, Exception __exception)
        {
            try
            {
                if (__state == 0 || __exception != null || pawn == null || !SimMain) return;
                var settings = pawn.playerSettings;
                if (settings == null || !settings.UsesConfigurableHostilityResponse) return;
                long elapsed = Stopwatch.GetTimestamp() - __state;
                int mode = (int)settings.hostilityResponse;
                if (mode < 0 || mode > 2) mode = 3;
                S.hCalls++;
                S.hStamps += elapsed;
                S.hModeCalls[mode]++;
                S.hModeStamps[mode] += elapsed;
                if (__result != null) { S.hNonNull++; S.hModeNonNull[mode]++; }
                Track(S.hPawns, pawn.thingIDNumber);
            }
            catch (Exception e) { InternalError("hostility", e); }
        }
    }

    // ---- plant TickLong (timing only) ------------------------------------------------------------------

    static class PlantTiming
    {
        public static void Install(Harmony h)
        {
            var target = AccessTools.DeclaredMethod(typeof(Plant), nameof(Plant.TickLong))
                ?? throw new MissingMethodException("Plant.TickLong not found");
            h.Patch(target,
                prefix: new HarmonyMethod(typeof(PlantTiming), nameof(Pre)) { priority = Priority.First },
                finalizer: new HarmonyMethod(typeof(PlantTiming), nameof(Final)) { priority = Priority.Last });
            LogPatchOwners("Plant.TickLong", target);
            Write("PLANTTICK timing installed.");
        }

        static void Pre(out long __state) => __state = Stopwatch.GetTimestamp();

        static void Final(Plant __instance, long __state, Exception __exception)
        {
            try
            {
                if (__state == 0 || !SimMain) return;
                long elapsed = Stopwatch.GetTimestamp() - __state;
                var def = __instance.def;
                // Same predicate Performance Optimizer uses to choose throttled plants.
                bool eligible = def?.plant != null && def.tickerType == TickerType.Long &&
                                (def.plant.harvestedThingDef == null || def.plant.harvestTag == "Wood");
                if (eligible) { S.pElCalls++; S.pElStamps += elapsed; }
                else { S.pOtherCalls++; S.pOtherStamps += elapsed; }
            }
            catch (Exception e) { InternalError("planttick", e); }
        }
    }
}
