using System;
using System.Collections.Generic;

namespace VoxelEngine.Magic;

/// <summary>
/// Where a world's spell visuals go, the spell twin of <see cref="Audio.WorldSounds"/>: a world that draws
/// frames plays each <see cref="SpellFx"/> at once (through the hook <see cref="World"/> gives it,
/// <see cref="SpellFeedback.Play"/>); a headless server instead queues it for its broadcast, which sends it to
/// the players near it. Main thread only.
/// </summary>
public sealed class WorldSpellFx
{
    private readonly List<SpellFx>? _pending;
    private readonly Action<SpellFx>? _play;

    /// <summary>A server-mode instance (<paramref name="serverMode"/>) queues; any other plays through <paramref name="play"/>.</summary>
    public WorldSpellFx(bool serverMode, Action<SpellFx>? play)
    {
        _pending = serverMode ? [] : null;
        _play = serverMode ? null : play;
    }

    /// <summary>The effects queued since the last <see cref="ClearPending"/> (always empty off a server).</summary>
    public IReadOnlyList<SpellFx> Pending => (IReadOnlyList<SpellFx>?)_pending ?? [];

    /// <summary>
    /// Shows <paramref name="fx"/>: drawn here, or queued for the players near it on a server, which holds at
    /// most <see cref="NetworkConfig.NetSpellFxPerBroadcast"/> between broadcasts and drops the rest.
    /// </summary>
    public void Emit(SpellFx fx)
    {
        if (_pending == null)
        {
            _play?.Invoke(fx);
            return;
        }
        if (_pending.Count < NetworkConfig.NetSpellFxPerBroadcast) _pending.Add(fx);
    }

    /// <summary>Forgets the queued effects once the server has sent them.</summary>
    public void ClearPending() => _pending?.Clear();
}
