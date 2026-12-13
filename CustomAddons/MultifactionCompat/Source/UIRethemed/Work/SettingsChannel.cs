using System;
using System.Collections.Generic;
using System.Linq;
using Multiplayer.API;
using RimWorld;
using Verse;

namespace MultifactionCompat.UIRethemed;

/// <summary>
/// The Work mod's priority settings, which are per-machine config that the simulation also reads.
///
/// - <c>maxPriority</c> is shared: the host's value is saved into the game and everybody is forced onto
///   it, because the priority scale itself (how pawns' stored priorities are interpreted, the load-time
///   rescale, schedule clamping) must be one number for the whole game.
/// - <c>defaultPriority</c>, <c>burningPriority</c> and <c>interestedPriority</c> (the starting priorities
///   given to a new colonist) are per faction: each player's own config applies to their own colonies. The
///   simulation reads them through <see cref="StoredFor"/> while a pawn's work settings are created, so
///   every peer uses the same per-faction values; a faction that has not published values yet uses the
///   host's.
///
/// Saved layout in <see cref="SharedSettings.values"/>:
/// <c>work.settings.maxPriority</c> (shared), <c>work.settings.{default,burning,interested}Priority</c>
/// (host's, the fallback), <c>work.settings.f{factionId}.{...}Priority</c> (per faction).
/// </summary>
internal sealed class SettingsChannel : StateChannel
{
    private const string Prefix = "work.settings.";
    private const string SourceKey = Prefix + "#source";
    private const string MaxKey = "maxPriority";

    public static readonly string[] FactionNames = { "defaultPriority", "burningPriority", "interestedPriority" };

    // The host's config as read at startup, before anything in this addon can touch the live settings.
    // Seeding uses this, never the live values, so a stray earlier write cannot become "the host's".
    private static Dictionary<string, string> ownConfig;

    public override string Id => "work.settings";

    public override bool TryInit(out string problem)
    {
        Available = WorkBindings.TryBind(out problem);
        if (Available) CaptureOwnConfig();
        return Available;
    }

    public override bool Active => SharedSettings.Instance != null && Local != null;

    private static object Local => WorkBindings.ModSettings.GetValue(null);

    /// <summary>The local player's colony, or null for a spectator.</summary>
    private static int? MyFactionId
    {
        get
        {
            var faction = MP.RealPlayerFaction;
            return faction?.def != null && faction.def.isPlayer ? faction.loadID : (int?)null;
        }
    }

    private static string FactionKey(int factionId, string name) => "f" + factionId + "." + name;

    // ---- engine hooks -------------------------------------------------------------------------

    public override void Snapshot(Dictionary<string, string> into)
    {
        var local = Local;
        into[MaxKey] = ((int)WorkBindings.SettingFields[MaxKey].GetValue(local)).ToString();
        if (MyFactionId is not { } id) return;
        foreach (var name in FactionNames)
            into[FactionKey(id, name)] = ((int)WorkBindings.SettingFields[name].GetValue(local)).ToString();
    }

    public override Dictionary<string, string> LoadBaseline()
    {
        var shared = SharedSettings.Instance;
        var view = new Dictionary<string, string>();
        if (shared == null) return view;
        if (shared.values.TryGetValue(Prefix + MaxKey, out var max)) view[MaxKey] = max;
        if (MyFactionId is not { } id) return view;
        foreach (var name in FactionNames)
            if (shared.values.TryGetValue(Prefix + FactionKey(id, name), out var value))
                view[FactionKey(id, name)] = value;
        return view;
    }

    public override void Write(string key, string payload)
    {
        if (payload == null) return;
        var shared = SharedSettings.Instance;
        if (shared == null) return;
        shared.values[Prefix + key] = payload;

        // Only the local player's own colony and the shared max are written into the live settings;
        // another player's per-faction values are just stored.
        string field = key == MaxKey ? MaxKey : null;
        if (field == null && MyFactionId is { } id)
            field = FactionNames.FirstOrDefault(name => key == FactionKey(id, name));
        if (field != null && int.TryParse(payload, out var number))
            WorkBindings.SettingFields[field].SetValue(Local, number);
    }

    public override void Applied(string key, string before, string after) => WorkBindings.MarkUiDirty();

    public override void GameChanged() => AdoptSharedValues(inSession: true);

    public override bool EnsureReady()
    {
        AdoptSharedValues(inSession: true);
        return FromHost(SharedSettings.Instance);
    }

    // ---- shared max / host seeding ------------------------------------------------------------

    private static bool FromHost(SharedSettings shared) =>
        shared is { seeded: true } && shared.values.TryGetValue(SourceKey, out var source) && source == "host";

    private static void CaptureOwnConfig()
    {
        if (ownConfig != null) return;
        var local = WorkBindings.ModSettings.GetValue(null);
        if (local == null) return;
        ownConfig = new Dictionary<string, string>();
        foreach (var name in WorkBindings.SettingNames)
            ownConfig[name] = ((int)WorkBindings.SettingFields[name].GetValue(local)).ToString();
    }

    /// <summary>
    /// Only a host seeds the saved values, from its own startup config, and only once a session frame is
    /// running (<paramref name="inSession"/>): while a save is still loading Multiplayer does not yet report
    /// the host as hosting. Everybody else takes the saved max. A non-host never seeds and never writes
    /// anything it did not get from a host's seed, so its own config is never overwritten by a guess.
    /// A player's own per-faction values are never overwritten here: their config is the source, and the
    /// sync engine publishes it.
    /// </summary>
    public static void AdoptSharedValues(bool inSession)
    {
        var shared = SharedSettings.Instance;
        if (shared == null || WorkBindings.ModSettings == null) return;
        var local = WorkBindings.ModSettings.GetValue(null);
        if (local == null) return;
        CaptureOwnConfig();

        if (inSession && !FromHost(shared) && MP.IsHosting && ownConfig != null)
            Seed(shared);
        if (!FromHost(shared)) return;

        if (shared.values.TryGetValue(Prefix + MaxKey, out var max) && int.TryParse(max, out var number))
            WorkBindings.SettingFields[MaxKey].SetValue(local, number);
    }

    private static void Seed(SharedSettings shared)
    {
        shared.values[Prefix + MaxKey] = ownConfig[MaxKey];
        foreach (var name in FactionNames)
            shared.values[Prefix + name] = ownConfig[name]; // fallback for factions that have not published yet
        shared.values[SourceKey] = "host";
        shared.seeded = true;
        Log.Message($"{StateSync.Tag} saved the host's Work priority settings into the game: shared max " +
                    $"{ownConfig[MaxKey]}; starting priorities are per faction, default for factions without their own " +
                    string.Join(", ", FactionNames.Select(n => n + "=" + ownConfig[n])) + ".");
    }

    // ---- simulation read ----------------------------------------------------------------------

    /// <summary>
    /// The value the simulation must use for a pawn of <paramref name="faction"/>: that faction's published
    /// value, else the host's, else null (not in a shared game, so the live setting stands).
    /// </summary>
    public static int? StoredFor(Faction faction, string name)
    {
        var shared = SharedSettings.Instance;
        if (!FromHost(shared)) return null;
        if (faction?.def != null && faction.def.isPlayer
            && shared.values.TryGetValue(Prefix + FactionKey(faction.loadID, name), out var own) && int.TryParse(own, out var a))
            return a;
        return shared.values.TryGetValue(Prefix + name, out var host) && int.TryParse(host, out var b) ? b : (int?)null;
    }
}
