using System;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Ranges;

namespace VoxelEngine.WorldGen.Alps;

/// <summary>
/// The sound rock and turf an alpine face shows (<see cref="ColumnData.Alpine"/>): from a column's top down to a few blocks
/// under its lowest neighbor no cave opens, no ore and no foreign stone shows, so a great face reads as one mass of rock and
/// a ramp as one green slope. The rock is gray stone in the gullies and pale limestone on the ribs, with a thin bed running
/// through both. A pure function of the column, its neighbors' heights and the seed.
/// </summary>
internal static class AlpineSkin
{
    /// <summary>Lays the skin of one column of the chunk whose lowest row is <paramref name="lowerBoundY"/>:
    /// <paramref name="lowest"/> is the lowest ground beside it, <paramref name="offset"/> the shift of the rock bands there
    /// (<see cref="CliffStrata.OffsetAt"/>).</summary>
    internal static void Lay(ushort[] blocks, int x, int z, int lowerBoundY, int height, int lowest, float offset, CraggySurface wears)
    {
        // Turf and loose stones keep the top the column fill gave them
        var top = wears is CraggySurface.Bare or CraggySurface.Pale ? height : height - 1;
        var from = Math.Max(lowerBoundY, Math.Min(lowest, height - 1) - AlpineConfig.SkinDepth);
        var to = Math.Min(lowerBoundY + Chunk.SizeMask, top);
        for (var y = from; y <= to; y++)
            blocks[Chunk.Idx(x, y - lowerBoundY, z)] =
                wears == CraggySurface.Turf && y > Math.Max(lowest, height - 1 - AlpineConfig.TurfHang) ? AlpineTurf.TurfBlock
                : RockAt(offset, y, wears);
    }

    private static ushort RockAt(float offset, int y, CraggySurface wears)
    {
        var bed = (y + offset) / AlpineConfig.BedSpacing;
        var pale = wears == CraggySurface.Pale;
        if (bed - MathF.Floor(bed) < AlpineConfig.BedShare) pale = !pale;
        return pale ? AlpineTurf.PaleBlock : TerrainGenerator.RockBlock;
    }
}
