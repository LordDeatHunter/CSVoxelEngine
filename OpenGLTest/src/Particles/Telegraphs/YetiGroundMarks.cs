using System;
using System.Collections.Generic;
using VoxelEngine.Entities.Wildlife;

namespace VoxelEngine.Particles.Telegraphs;

/// <summary>
/// The ground marks of a yeti's slam (GL-free): while its fists hang overhead the edge of the ring they will send out
/// fills in, in the blow color, so a player sees how far to step back; at the impact a ring of frost runs out from
/// the fists to that edge. Read from the yeti's own clocks (<see cref="Yeti.SlamWindup01"/>,
/// <see cref="Yeti.SlamRing01"/>), so the authoritative world and a client's mirror draw the same marks.
/// </summary>
public static class YetiGroundMarks
{
    /// <summary>Appends every mark of <paramref name="yeti"/> to <paramref name="into"/>.</summary>
    public static void Collect(Yeti yeti, List<GroundMark> into)
    {
        if (yeti.IsDead) return;
        const float radius = YetiConfig.SlamRadiusBlocks;
        const float band = YetiConfig.SlamMarkBandBlocks;
        if (yeti.SlamWindup01 is { } windup)
            into.Add(GroundMark.Ring(yeti.SlamPoint, radius - band, radius, windup, JuiceConfig.TelegraphBlowColor));
        if (yeti.SlamRing01 is not { } ring) return;
        var outer = radius * ring;
        into.Add(GroundMark.Ring(yeti.SlamPoint, MathF.Max(0f, outer - band * 2f), outer, 1f, YetiConfig.ShockRingColor));
    }
}
