using System;
using System.Collections.Generic;
using HarmonyLib;
using Multiplayer.API;
using Verse;

namespace MultifactionCompat.UIRethemed;

/// <summary>
/// Generic "edit locally, agree globally" engine for UI mods that write straight into game state.
///
/// Vanilla Multiplayer syncs the vanilla UI's calls (SetPriority, SetAssignment, ...). The UI Rethemed
/// mods add their own saved state (per-task priorities, hourly work schedules, roles) and their own
/// per-machine settings, and edit them with plain dictionary writes. Nothing tells the other player,
/// but the simulation reads that state, so the two machines pick different jobs and desync.
///
/// Instead of wrapping every edit path in the mods (there are hundreds, and updates add more), this
/// watches the state itself, once per frame, in the gap where only UI code can have changed it:
///
///   Update:   [prefix: diff against last agreed state; send each change; put the old value back]
///             [simulation + commands run: every peer applies the same value at the same tick]
///             [postfix: whatever the simulation did is the new agreed state]
///   OnGUI:    the mod's UI edits live objects ... (picked up by the next prefix)
///
/// Because the live object is reverted before any tick runs, the simulation never reads a value the
/// other peers do not have. The edit reappears when the command executes (the same round trip every
/// vanilla Multiplayer UI action has).
/// </summary>
internal static class StateSync
{
    public const string Tag = "[UI Rethemed MP]";
    private const int PendingFrames = 300;
    private const int SendLogLimit = 30;
    private const string RemovedMarker = "-";
    private const string ValuePrefix = "+";

    private static readonly List<StateChannel> channels = new();
    private static readonly Dictionary<string, Dictionary<string, string>> baselines = new();
    private static readonly Dictionary<string, string> pending = new();
    private static readonly Dictionary<string, int> pendingFrame = new();
    private static readonly Dictionary<string, string> scratch = new();
    private static readonly List<KeyValuePair<string, string>> changes = new();
    private static Game lastGame;
    private static int frame;
    private static int sendsLogged;
    private static int appliesLogged;
    private static bool failureLogged;
    private static bool unsyncedLogged;

    public static IReadOnlyList<StateChannel> Channels => channels;

    public static void Register(StateChannel channel)
    {
        if (!channel.TryInit(out var problem))
        {
            Log.Error($"{Tag} {channel.Id}: {problem} Edits to this state will NOT sync and will desync with other players until this addon is updated.");
            return;
        }

        channels.Add(channel);
        baselines[channel.Id] = new Dictionary<string, string>();
    }

    public static void Install(Harmony harmony)
    {
        // Registered unconditionally so the handler order is identical for every player.
        MP.RegisterSyncMethod(typeof(StateSync), nameof(ApplyState));

        var update = AccessTools.Method(typeof(TickManager), nameof(TickManager.TickManagerUpdate));
        harmony.Patch(update,
            prefix: new HarmonyMethod(typeof(StateSync), nameof(Prefix)) { priority = Priority.First },
            postfix: new HarmonyMethod(typeof(StateSync), nameof(Postfix)) { priority = Priority.Last });
    }

    private static bool Ready =>
        channels.Count > 0 && MP.IsInMultiplayer && Current.ProgramState == ProgramState.Playing && Current.Game != null;

    private static Dictionary<string, string> Baseline(StateChannel channel) =>
        channel.LoadBaseline() ?? baselines[channel.Id];

    private static void Prefix()
    {
        try { Reconcile(); }
        catch (Exception e) { LogFailure(e); }
    }

    private static void Postfix()
    {
        try
        {
            if (!Ready || !ReferenceEquals(Current.Game, lastGame)) return;
            foreach (var channel in channels)
            {
                if (!channel.Active || channel.LoadBaseline() != null) continue;
                var baseline = baselines[channel.Id];
                baseline.Clear();
                channel.Snapshot(baseline);
            }
        }
        catch (Exception e) { LogFailure(e); }
    }

    private static void Reconcile()
    {
        if (!Ready)
        {
            lastGame = null;
            return;
        }

        // False while ticking, executing commands, reloading or in a long event: UI cannot be editing then.
        if (!MP.InInterface) return;

        frame++;
        if (!ReferenceEquals(Current.Game, lastGame))
        {
            Rebase();
            return;
        }

        foreach (var channel in channels)
        {
            if (!channel.Active || !channel.EnsureReady()) continue;
            var baseline = Baseline(channel);
            scratch.Clear();
            channel.Snapshot(scratch);
            changes.Clear();

            foreach (var entry in scratch)
                if (!baseline.TryGetValue(entry.Key, out var agreed) || agreed != entry.Value)
                    changes.Add(new KeyValuePair<string, string>(entry.Key, entry.Value));
            foreach (var entry in baseline)
                if (!scratch.ContainsKey(entry.Key))
                    changes.Add(new KeyValuePair<string, string>(entry.Key, null));
            if (changes.Count == 0) continue;

            // Revert first (state only), then send: nothing below can run a tick in between.
            var toSend = new List<KeyValuePair<string, string>>(changes);
            foreach (var change in toSend)
            {
                baseline.TryGetValue(change.Key, out var agreed);
                channel.Write(change.Key, agreed);
                channel.Reverted(change.Key);
            }
            foreach (var change in toSend)
                Send(channel, change.Key, change.Value);
        }
    }

    private static void Rebase()
    {
        lastGame = Current.Game;
        pending.Clear();
        pendingFrame.Clear();
        foreach (var channel in channels)
        {
            if (!channel.Active) continue;
            channel.GameChanged();
            if (channel.LoadBaseline() != null) continue;
            var baseline = baselines[channel.Id];
            baseline.Clear();
            channel.Snapshot(baseline);
        }
    }

    private static void Send(StateChannel channel, string key, string payload)
    {
        var pendingKey = channel.Id + "|" + key;
        var encoded = payload == null ? RemovedMarker : ValuePrefix + payload;
        if (pending.TryGetValue(pendingKey, out var sent) && sent == encoded
            && frame - pendingFrame[pendingKey] < PendingFrames)
            return;

        pending[pendingKey] = encoded;
        pendingFrame[pendingKey] = frame;
        if (sendsLogged++ < SendLogLimit)
            Log.Message($"{Tag} syncing {channel.Id} edit for {key}.");
        ApplyState(channel.Id, key, encoded);
    }

    /// <summary>
    /// Runs on every peer, inside the command, at the same tick. When called from the UI frame hook
    /// Multiplayer sends it and skips this body on the caller, so the caller's reverted state stays
    /// until the command comes back.
    /// </summary>
    public static void ApplyState(string channelId, string key, string encoded)
    {
        if (!MP.IsExecutingSyncCommand)
        {
            // Multiplayer did not intercept the call. Applying here would be an unsynced edit.
            if (!unsyncedLogged)
            {
                unsyncedLogged = true;
                Log.Error($"{Tag} sync was not engaged for {channelId}; the edit was dropped instead of applied locally.");
            }
            return;
        }

        var channel = channels.Find(c => c.Id == channelId);
        if (channel == null || !channel.Active) return;

        var payload = encoded.StartsWith(ValuePrefix, StringComparison.Ordinal) ? encoded.Substring(1) : null;
        var baseline = Baseline(channel);
        baseline.TryGetValue(key, out var before);

        channel.Write(key, payload);
        if (payload == null) baseline.Remove(key);
        else baseline[key] = payload;

        pending.Remove(channelId + "|" + key);
        channel.Applied(key, before, payload);

        // Logged on every peer (the sender's "syncing" line only says an edit was sent), so each player's
        // own log shows the value really landed in their copy of the game.
        if (appliesLogged++ < SendLogLimit)
            Log.Message($"{Tag} applied {channelId} {(payload == null ? "removal" : "edit")} for {key}" +
                        $"{(MP.IsExecutingSyncCommandIssuedBySelf ? "" : " from another player")}.");
    }

    private static void LogFailure(Exception e)
    {
        if (failureLogged) return;
        failureLogged = true;
        Log.Error($"{Tag} state sync failed and will keep retrying quietly; edits to UI Rethemed state may desync: {e}");
    }
}
