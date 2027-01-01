using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Structures;

namespace VoxelEngine.WorldGen.Coast;

/// <summary>
/// What lies and grows on a wide beach's sand (<see cref="Biome.Beach"/>), by how high the sand stands over the sea: the
/// tide line's shells, starfish, seaweed and driftwood, a thin scatter of the same further up, and on the dry back of the
/// beach tufts of beach grass and sea oats and the fronds and stones under the palms. Patchy, never a carpet
/// (<see cref="WideBeaches.LitterShare"/>). A pure, seeded roll per column; each low prop is turned one of four ways.
/// </summary>
public static class BeachProps
{
    private const int Salt = 0x42504C52; // BPLR

    private static readonly ushort[] TideBlocks = Ids("dried_seaweed", "scallop_shell", "driftwood", "starfish",
        "spiral_shell", "stone_pebble_pile", "conch_shell");
    private static readonly ushort[] DryBlocks = Ids("scallop_shell", "spiral_shell", "driftwood", "stone_pebble_pile");
    private static readonly ushort GrassBlock = ContentRegistry.RequireBlock("beach_grass").Id;
    private static readonly ushort OatsBlock = ContentRegistry.RequireBlock("sea_oats").Id;
    private static readonly ushort FrondBlock = ContentRegistry.RequireBlock("palm_frond").Id;

    private static ushort[] Ids(params string[] names)
    {
        var ids = new ushort[names.Length];
        for (var i = 0; i < names.Length; i++) ids[i] = ContentRegistry.RequireBlock(names[i]).Id;
        return ids;
    }

    /// <summary>The prop the sand of column (<paramref name="x"/>, <paramref name="z"/>) at <paramref name="height"/>
    /// carries and its state byte, or air. The stamp still checks the ground, the air over it and the water.</summary>
    internal static ushort PropAt(int x, int z, int height, out byte state)
    {
        state = 0;
        var hash = SplitMix64.Hash(x, z, WorldGenerationConfig.Seed ^ Salt);
        var roll = SplitMix64.Unit(hash, 0);
        // The cheap roll first: most columns hold nothing whatever the patch
        if (roll >= BeachConfig.MaxPropChance) return BlockType.Air;
        var over = height - WorldGenerationConfig.SeaLevel;
        var facing = (byte)(SplitMix64.Mix(hash + 5) & 3);
        var pick = SplitMix64.Unit(hash, 1);

        if (over <= 0)
        {
            if (roll >= BeachConfig.TideChance * WideBeaches.LitterShare(x, z)) return BlockType.Air;
            return Turned(TideBlocks[Pick(BeachConfig.TideWeights, pick)], facing, out state);
        }
        if (roll < BeachConfig.DryChance * WideBeaches.LitterShare(x, z))
            return Turned(DryBlocks[Pick(BeachConfig.DryWeights, pick)], facing, out state);
        // The rolls above DryChance are the back of the beach's
        if (over < BeachConfig.GrassHeight || roll < BeachConfig.DryChance) return BlockType.Air;
        if (roll < BeachConfig.DryChance + BeachConfig.FrondChance)
            return WideBeaches.GroveShare(x, z) > 0.35f ? Turned(FrondBlock, facing, out state) : BlockType.Air;
        if (roll >= BeachConfig.MaxPropChance * WideBeaches.TuftShare(x, z)) return BlockType.Air;
        return pick < BeachConfig.OatsShare ? OatsBlock : GrassBlock;
    }

    // A pebble pile's state is its count, so only a facing block is turned
    private static ushort Turned(ushort block, byte facing, out byte state)
    {
        state = BlockType.ById[block].HasHorizontalFacing ? facing : (byte)0;
        return block;
    }

    private static int Pick(float[] weights, float pick)
    {
        var total = 0f;
        foreach (var w in weights) total += w;
        pick *= total;
        var i = 0;
        while (i < weights.Length - 1 && pick >= weights[i]) pick -= weights[i++];
        return i;
    }

    /// <summary>Lays the props of the chunk at world origin (<paramref name="worldX0"/>, <paramref name="worldY0"/>,
    /// <paramref name="worldZ0"/>) into air over its beaches' dry sand.</summary>
    public static void Stamp(ushort[] blocks, ref byte[]? state, ColumnData column, int worldX0, int worldY0, int worldZ0)
    {
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var i = (x << Chunk.SizeShift) | z;
            if (column.Biomes[i] != Biome.Beach) continue;
            var height = column.Heights[i];
            var ly = height + 1 - worldY0;
            if (ly < 1 || ly >= Chunk.Size || height < column.WaterLevel[i]) continue;
            if (blocks[Chunk.Idx(x, ly - 1, z)] != TerrainGenerator.SandBlock
                || blocks[Chunk.Idx(x, ly, z)] != BlockType.Air) continue;
            var worldX = worldX0 + x;
            var worldZ = worldZ0 + z;
            var prop = PropAt(worldX, worldZ, height, out var facing);
            if (prop == BlockType.Air || FeatureExclusion.Intersects(worldX, worldZ, worldX, worldZ)) continue;
            StructureStamper.WriteCell(blocks, ref state, Chunk.Idx(x, ly, z), prop, facing);
        }
    }

    internal static StampBand WriteBand(ColumnData column) => new(column.MinHeight + 1, column.MaxHeight + 1);
}
