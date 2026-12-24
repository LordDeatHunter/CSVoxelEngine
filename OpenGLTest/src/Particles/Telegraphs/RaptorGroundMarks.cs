using System.Collections.Generic;
using VoxelEngine.Entities.SkyMobs;

namespace VoxelEngine.Particles.Telegraphs;

/// <summary>
/// The ground mark of a galeraptor (GL-free): the decal of its live <see cref="RaptorMark"/>, the exact ground its
/// committed swoop sweeps, its gust blows down or its boulder comes down on, in the blow color. Read from the raptor's
/// own mark, which the authoritative raptor laid or a client's mirror took from the wire, so both draw the same.
/// </summary>
public static class RaptorGroundMarks
{
    /// <summary>Appends the mark of <paramref name="raptor"/>, if it has one, to <paramref name="into"/>.</summary>
    public static void Collect(Galeraptor raptor, List<GroundMark> into)
    {
        if (raptor.IsDead || raptor.IsDying || raptor.Mark is not { } mark) return;
        into.Add(mark.ToGround(JuiceConfig.TelegraphBlowColor));
    }
}
