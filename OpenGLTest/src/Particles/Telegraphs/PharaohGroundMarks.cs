using System.Collections.Generic;
using VoxelEngine.Entities.PyramidMobs;

namespace VoxelEngine.Particles.Telegraphs;

/// <summary>
/// The ground marks of a pharaoh (GL-free): the exact floor each of its live <see cref="PharaohMark"/>s strikes, a blow's in
/// the blow color, the sun's in gold and the sand's in its own. Read from the body's own marks, which the authoritative fight
/// laid or a client's mirror took from the wire, so both draw the same.
/// </summary>
public static class PharaohGroundMarks
{
    /// <summary>Appends every mark of <paramref name="pharaoh"/> to <paramref name="into"/>.</summary>
    public static void Collect(Pharaoh pharaoh, List<GroundMark> into)
    {
        if (pharaoh.IsDead || pharaoh.IsDying) return;
        PharaohGround.Add(pharaoh.Marks, into, JuiceConfig.TelegraphBlowColor, JuiceConfig.PharaohSunColor,
            JuiceConfig.PharaohSandMarkColor);
    }
}
