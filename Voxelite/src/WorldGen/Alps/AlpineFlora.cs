using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Ranges;

namespace VoxelEngine.WorldGen.Alps;

/// <summary>
/// What grows on the high turf (<see cref="CraggySurface.Turf"/>): scattered tufts of grass and small patches of one alpine
/// flower each, no bushes, ferns or tall flowers. A pure function of (x, z) and the seed over the column's own dress, so
/// chunks agree without shared state.
/// </summary>
internal static class AlpineFlora
{
    private const int GrowthSalt = 0x414C5046; // "ALPF"

    private static readonly ushort[] Flowers =
        [ContentRegistry.RequireBlock("buttercup").Id, ContentRegistry.RequireBlock("cornflower").Id, ContentRegistry.RequireBlock("poppy").Id];

    /// <summary>The plant over the turf at (x, z), or air.</summary>
    private static ushort PlantAt(int x, int z)
    {
        var hash = SplitMix64.Hash(x, z, WorldGenerationConfig.Seed ^ GrowthSalt);
        var roll = SplitMix64.Unit(hash, 0);
        var patch = AlpineTurf.FlowerPatch(x, z, out var kind);
        if (patch && roll < AlpineConfig.FlowerShare) return Flowers[(int)(kind * Flowers.Length) % Flowers.Length];
        return SplitMix64.Unit(hash, 1) < AlpineConfig.TuftShare ? FoliageGenerator.GrassTuftBlock : BlockType.Air;
    }

    /// <summary>Stamps the plants one cell above the turf, into air inside this chunk.</summary>
    internal static void Stamp(ushort[] blocks, ColumnData column, int worldX0, int worldY0, int worldZ0)
    {
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var i = (x << Chunk.SizeShift) | z;
            if (column.Alpine![i] != CraggySurface.Turf) continue;
            var ly = column.Heights[i] + 1 - worldY0;
            // ly == 0 puts the ground in the chunk below, out of reach of a pure per-chunk stamp
            if (ly < 1 || ly >= Chunk.Size || !SurfaceClearance.Allows(column.Heights[i], 1)) continue;
            var cell = Chunk.Idx(x, ly, z);
            if (blocks[cell] != BlockType.Air || blocks[Chunk.Idx(x, ly - 1, z)] != AlpineTurf.TurfBlock) continue;
            var plant = PlantAt(worldX0 + x, worldZ0 + z);
            if (plant != BlockType.Air) blocks[cell] = plant;
        }
    }

    /// <summary>Every world y <see cref="Stamp"/> can write.</summary>
    internal static StampBand WriteBand(ColumnData column) => new(column.MinHeight + 1, column.MaxHeight + 1);
}
