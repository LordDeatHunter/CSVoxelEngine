using System.Collections.Generic;
using VoxelEngine.Entities.GardenMobs;

namespace VoxelEngine.Particles.Telegraphs;

/// <summary>
/// The ground marks of a garden boss (GL-free): the decals of its live <see cref="GardenMark"/>s, the exact floor each
/// strikes, in the blow color, and standing thorns in their own, since they stay; a shockwave has only the ring that runs
/// out over the floor right before it, since the floor itself shows it. Read from the body's own marks, which the
/// authoritative fight laid or a client's mirror took from the wire, so both draw the same.
/// </summary>
public static class GardenGroundMarks
{
    /// <summary>Appends every mark of <paramref name="boss"/> to <paramref name="into"/>.</summary>
    public static void Collect(GardenBoss boss, List<GroundMark> into)
    {
        if (boss.IsDead || boss.IsDying) return;
        foreach (var mark in boss.Marks)
            mark.AddGround(into, JuiceConfig.TelegraphBlowColor, JuiceConfig.GardenThornColor);
    }
}
