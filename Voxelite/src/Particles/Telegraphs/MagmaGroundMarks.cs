using System.Collections.Generic;
using VoxelEngine.Entities.CaveMobs;

namespace VoxelEngine.Particles.Telegraphs;

/// <summary>
/// The ground marks of a Magma Elemental (GL-free): one decal per live <see cref="MagmaMark"/>, the exact ground its
/// strike covers, in the blow color, and the ring where it will surface in a dark ember red that stays clear over the
/// glowing, moving lava (which itself shows where the body is, <c>VolcanoBossEffects.Stir</c>). Read from the body's
/// own marks, which the authoritative fight laid or a client's mirror took from the wire, so both draw the same.
/// </summary>
public static class MagmaGroundMarks
{
    /// <summary>Appends every mark of <paramref name="boss"/> to <paramref name="into"/>.</summary>
    public static void Collect(MagmaElemental boss, List<GroundMark> into)
    {
        if (boss.IsDead || boss.IsDying) return;
        foreach (var mark in boss.Marks)
            into.Add(mark.ToGround(mark.Kind == MagmaMarkKind.Surfacing
                ? JuiceConfig.MagmaSurfacingColor
                : JuiceConfig.TelegraphBlowColor));
    }
}
