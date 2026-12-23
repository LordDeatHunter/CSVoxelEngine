using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities.CaveMobs;

namespace VoxelEngine.Particles.Telegraphs;

/// <summary>
/// The ground marks of a Magma Elemental (GL-free): one decal per live <see cref="MagmaMark"/>, the exact ground its
/// strike covers, in the blow color; the ring where it will surface in the hot color, with the wake that leads to it
/// while it glides under the lava, a strip from where it is to that ring. Read from the body's own marks, which the
/// authoritative fight laid or a client's mirror took from the wire, so both draw the same.
/// </summary>
public static class MagmaGroundMarks
{
    /// <summary>Appends every mark of <paramref name="boss"/> to <paramref name="into"/>.</summary>
    public static void Collect(MagmaElemental boss, List<GroundMark> into)
    {
        if (boss.IsDead || boss.IsDying) return;
        foreach (var mark in boss.Marks)
        {
            if (mark.Kind != MagmaMarkKind.Surfacing)
            {
                into.Add(mark.ToGround(JuiceConfig.TelegraphBlowColor));
                continue;
            }
            into.Add(mark.ToGround(JuiceConfig.MagmaHotColor));
            if (TryWake(boss, mark, out var wake)) into.Add(wake);
        }
    }

    /// <summary>The wake of a body gliding toward the ring <paramref name="surfacing"/>: a strip on the lava from under
    /// it to the ring's edge; none once it is there or while it is up.</summary>
    public static bool TryWake(MagmaElemental boss, in MagmaMark surfacing, out GroundMark wake)
    {
        wake = default;
        if (!boss.IsSubmerged) return false;
        var from = new Vector3(boss.Position.X, surfacing.Origin.Y, boss.Position.Z);
        var to = surfacing.Origin - from;
        var length = to.Length() - surfacing.Outer;
        if (length <= 0.5f) return false;
        wake = GroundMark.Strip(from, Vector3.Normalize(to), length, JuiceConfig.MagmaWakeHalfWidth, 1f,
            JuiceConfig.MagmaHotColor);
        return true;
    }
}
