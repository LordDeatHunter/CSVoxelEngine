using System;
using VoxelEngine.Chunks;

namespace VoxelEngine.WorldGen.Trees;

/// <summary>
/// The generated ground the trees of one build grow over. Growth asks the height under every free cell and leaf it tries,
/// so the chunk columns read last are kept here in front of <see cref="ColumnCache"/>. One owner, not thread-safe.
/// </summary>
internal sealed class GrowthGround
{
    // Slots a side: a batch and its neighbors' crowns span more columns, but one tree stands over a few
    private const int Side = 4;

    private readonly (int X, int Z, ColumnData? Column)[] _columns = new (int, int, ColumnData?)[Side * Side];

    /// <summary>The terrain heightmap, raised to the water level in a column <see cref="ChunkTerrainFill"/> floods (the
    /// same Bed &lt; level rule), so no limb or leaf is planned into a cell the stamp would then find full of water: a
    /// drowned parent would leave the rest of the limb floating above the surface.</summary>
    internal int WaterHeight(int x, int z)
    {
        var column = ColumnOf(x, z);
        var li = IndexOf(x, z);
        var height = column.Heights[li];
        var level = column.WaterLevel[li];
        return WorldGenerationConfig.WaterEnabled && column.Bed[li] < level ? Math.Max(height, level) : height;
    }

    /// <summary>The terrain heightmap alone: the water's floor in a flooded column.</summary>
    internal int FloorHeight(int x, int z) => ColumnOf(x, z).Heights[IndexOf(x, z)];

    private ColumnData ColumnOf(int x, int z)
    {
        var (cx, cz) = (x >> Chunk.SizeShift, z >> Chunk.SizeShift);
        ref var slot = ref _columns[(cx & (Side - 1)) * Side + (cz & (Side - 1))];
        if (slot.Column == null || slot.X != cx || slot.Z != cz) slot = (cx, cz, ColumnCache.Get(cx, cz));
        return slot.Column!;
    }

    private static int IndexOf(int x, int z) => ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask);
}
