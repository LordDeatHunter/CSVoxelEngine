using System;
using System.Collections.Generic;
using VoxelEngine.Entities.Wildlife;

namespace VoxelEngine.Particles.Telegraphs;

/// <summary>
/// The ring of frost a yeti's slam sends out over the ground (GL-free), from the fists to the edge of what the slam
/// strikes: the look of the impact, drawn as a <see cref="GroundMark"/>, never a warning before it (an ordinary mob's
/// wind-up pose is its tell, see <see cref="BossGroundMarks"/>). Read from the yeti's own clock
/// (<see cref="Yeti.SlamRing01"/>), so the authoritative world and a client's mirror draw the same ring.
/// </summary>
public static class YetiShockRing
{
    /// <summary>Appends the running ring of <paramref name="yeti"/>, if there is one, to <paramref name="into"/>.</summary>
    public static void Collect(Yeti yeti, List<GroundMark> into)
    {
        if (yeti.IsDead || yeti.SlamRing01 is not { } ring) return;
        var outer = YetiConfig.SlamRadiusBlocks * ring;
        into.Add(GroundMark.Ring(yeti.SlamPoint, MathF.Max(0f, outer - YetiConfig.ShockRingBandBlocks), outer, 1f,
            YetiConfig.ShockRingColor));
    }
}
