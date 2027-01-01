using System.Collections.Generic;
using System.Runtime.CompilerServices;
using VoxelEngine.Player;

namespace VoxelEngine.Magic.Arcana.Casting;

/// <summary>
/// Paces what a trait does at most now and then for one caster: a patch left where the spell lands, a bolt from the
/// sky, a thread of life. A spell cast once lands many times in one instant (a boulder's splash, a run of spikes) and a
/// held one lands every tick; without the gate each landing would leave its own patch. It holds no caster alive.
/// </summary>
internal sealed class TraitGate
{
    private readonly ConditionalWeakTable<PlayerContext, Dictionary<string, double>> _last = new();

    /// <summary>Whether <paramref name="what"/> may happen for <paramref name="caster"/> at <paramref name="now"/>:
    /// true, and remembered, when it last did at least <paramref name="gapSeconds"/> ago.</summary>
    public bool Open(PlayerContext caster, string what, double now, float gapSeconds)
    {
        var last = _last.GetOrCreateValue(caster);
        if (last.TryGetValue(what, out var at) && now - at < gapSeconds && now >= at) return false;
        last[what] = now;
        return true;
    }
}
