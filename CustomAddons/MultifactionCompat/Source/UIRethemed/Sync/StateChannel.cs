using System.Collections.Generic;

namespace MultifactionCompat.UIRethemed;

/// <summary>
/// One piece of a UI mod's saved or per-machine state that the simulation reads and that the
/// mod's own UI edits directly. A channel exposes that state as <c>key -> text payload</c> so
/// <see cref="StateSync"/> can detect an edit, send it as a Multiplayer command, and apply the
/// identical value on every peer at the same simulation tick.
/// </summary>
internal abstract class StateChannel
{
    /// <summary>Stable id sent over the wire. Never rename; it is part of the command payload.</summary>
    public abstract string Id { get; }

    /// <summary>Set by <see cref="TryInit"/>; a channel that fails to bind to the mod is skipped.</summary>
    public bool Available { get; protected set; }

    /// <summary>Bind to the mod's types. Return false and set <paramref name="problem"/> when the mod changed shape.</summary>
    public abstract bool TryInit(out string problem);

    /// <summary>False while the underlying component does not exist (no game loaded yet).</summary>
    public abstract bool Active { get; }

    /// <summary>Fill <paramref name="into"/> with the live state. Empty/default entries must be omitted.</summary>
    public abstract void Snapshot(Dictionary<string, string> into);

    /// <summary>
    /// Write one key into the live state and nothing else (no jobs, no notifications that other
    /// peers would not also perform). A null payload removes the key. Used for revert and apply.
    /// </summary>
    public abstract void Write(string key, string payload);

    /// <summary>
    /// Side effects the mod would normally run right after an edit (re-ordering a pawn's work,
    /// ending a job that is no longer allowed). Runs on every peer, only inside the sync command.
    /// </summary>
    public virtual void Applied(string key, string before, string after) { }

    /// <summary>Called after local state was put back to the last agreed value.</summary>
    public virtual void Reverted(string key) { }

    /// <summary>
    /// The last agreed state when it is kept outside the live objects (per-machine mod settings
    /// keep it in the save instead). Null means the engine tracks it from snapshots.
    /// </summary>
    public virtual Dictionary<string, string> LoadBaseline() => null;

    /// <summary>
    /// False while the channel has no agreed state yet (the settings channel before a host has seeded
    /// it). Checked every frame; a channel may use this to retry becoming ready.
    /// </summary>
    public virtual bool EnsureReady() => true;

    /// <summary>Called when a different game object was loaded (join point, reload, new game).</summary>
    public virtual void GameChanged() { }
}
