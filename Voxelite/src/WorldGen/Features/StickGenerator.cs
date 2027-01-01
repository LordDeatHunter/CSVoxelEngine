using System;
using VoxelEngine.Chunks;
using VoxelEngine.Content;

namespace VoxelEngine.WorldGen.Features;

/// <summary>
/// Sticks lying on the ground: the worldgen scatter of <c>block/branch_pile</c> (its look is
/// <see cref="BranchPileGenerator"/>'s), one stick mostly and two now and then, never more. They lie where wood falls:
/// thickly within <see cref="WorldFeatureConfig.StickTreeReach"/> of a leafy tree's trunk, thinly on the open ground
/// of a wooded biome (forest, taiga, jungle, swamp, a savanna thinner still), and only on ground of the
/// <see cref="GroundTag"/> tag, so never on sand, snow or rock. A pure function of (x, z) and the seed like
/// <see cref="PebbleGenerator"/>, so chunks agree without shared state. <see cref="WorldGenProfile.Dynamic"/> only: a
/// Legacy world keeps its frozen generation.
/// </summary>
public static class StickGenerator
{
    /// <summary>The tag (<c>data/tags</c>) of the ground blocks a stick may lie on.</summary>
    public const string GroundTag = "stick_ground";

    private const int DensitySalt = 0x571C01;
    private const int PairSalt = 0x571C02;

    /// <summary>The pile this generator stamps; resolved once in the static constructor.</summary>
    public static readonly ushort PileBlock;

    static StickGenerator()
    {
        PileBlock = ContentRegistry.RequireBlock("branch_pile").Id;
    }

    /// <summary>
    /// Whether the surface column (x, z) of stored biome <paramref name="biome"/> holds sticks, before the ground, air
    /// and water checks of the stamp, and how many (<see cref="CountAt"/>). One density roll decides: under the
    /// biome's open-ground share it lies anywhere, under the near-tree share only with a leafy tree rooted in reach.
    /// A column the flower scatter claims stays the flower's.
    /// </summary>
    public static bool TryGetSticks(int x, int z, Biome biome, out int count)
    {
        count = 0;
        var roll = UnitHash(x, z, DensitySalt);
        if (roll >= WorldFeatureConfig.StickNearTreeDensity) return false;
        if (FeatureExclusion.Intersects(x, z, x, z)) return false;
        if (roll >= OpenDensity(biome) && !IsNearLeafyTree(x, z)) return false;
        if (FlowerGenerator.ClaimsColumn(x, z, biome)) return false;
        count = CountAt(x, z);
        return true;
    }

    /// <summary>Sticks in the natural pile at (x, z): one, or two with
    /// <see cref="WorldFeatureConfig.StickPairChance"/>.</summary>
    public static int CountAt(int x, int z) => UnitHash(x, z, PairSalt) < WorldFeatureConfig.StickPairChance ? 2 : 1;

    /// <summary>The share of open ground (no tree in reach) of a biome that holds sticks: the wooded biomes' litter, a
    /// savanna's thinner one, none anywhere else.</summary>
    public static float OpenDensity(Biome biome) => biome switch
    {
        Biome.Forest or Biome.Taiga or Biome.Jungle or Biome.Swamp => WorldFeatureConfig.StickOpenDensity,
        Biome.Savanna => WorldFeatureConfig.StickSavannaOpenDensity,
        _ => 0f,
    };

    /// <summary>Whether a tree with leaves roots within <see cref="WorldFeatureConfig.StickTreeReach"/> columns of
    /// (x, z), its own column excluded (the trunk stands there). A cactus or a dead tree drops no sticks.</summary>
    public static bool IsNearLeafyTree(int x, int z)
    {
        const int reach = WorldFeatureConfig.StickTreeReach;
        for (var cx = (x - reach) >> Chunk.SizeShift; cx <= (x + reach) >> Chunk.SizeShift; cx++)
        for (var cz = (z - reach) >> Chunk.SizeShift; cz <= (z + reach) >> Chunk.SizeShift; cz++)
            foreach (var trunk in TreeTrunks.In(cx, cz))
            {
                if (Math.Abs(trunk.X - x) > reach || Math.Abs(trunk.Z - z) > reach) continue;
                if (trunk.Species.HasLeaves && (trunk.X != x || trunk.Z != z)) return true;
            }
        return false;
    }

    /// <summary>
    /// Stamps the sticks onto the surface: one block above the heightmap, into air only, and only over ground of the
    /// <see cref="GroundTag"/> tag inside this chunk (a carve below leaves the cell empty instead of floating, and a
    /// pebble pile, a trunk or snow already in the cell keeps it). A pair writes its count into the state byte; a
    /// lone stick leaves it 0, which a branch pile reads as one. Runs on a generation worker thread, after the
    /// pebbles and before the flowers and the grass.
    /// </summary>
    public static void Stamp(ushort[] blocks, ref byte[]? state, ColumnData column, int worldX0, int worldY0, int worldZ0)
    {
        if (WorldSeed.Profile != WorldGenProfile.Dynamic) return;
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var ci = (x << Chunk.SizeShift) | z;
            var height = column.Heights[ci];
            var ly = height + 1 - worldY0;
            // ly == 0 puts the ground in the chunk below, out of reach of a pure per-chunk stamp
            if (ly < 1 || ly >= Chunk.Size) continue;

            var i = Chunk.Idx(x, ly, z);
            if (blocks[i] != BlockType.Air) continue;
            int wx = worldX0 + x, wz = worldZ0 + z;
            // Every test is pure, so the order is free: the density roll rejects nearly every column before the ground's
            // tag, the tree search and the water level are read
            if (!TryGetSticks(wx, wz, column.Biomes[ci], out var count)) continue;
            if (!ContentRegistry.IsInTag(GroundTag, blocks[Chunk.Idx(x, ly - 1, z)])) continue;
            if (TerrainGenerator.IsWaterColumn(wx, wz, height)) continue;

            blocks[i] = PileBlock;
            if (count < 2) continue;
            state ??= new byte[Chunk.BlockCount];
            state[i] = (byte)count;
        }
    }

    /// <summary>
    /// Every world y <see cref="Stamp"/> can write in this chunk column: it writes only the cell at
    /// <c>ly = height + 1 - worldY0</c>, one above a column height, so the band is
    /// <see cref="StampBand.AboveSurface"/>.
    /// </summary>
    internal static StampBand WriteBand(ColumnData column) => StampBand.AboveSurface(column);

    private static float UnitHash(int x, int z, int salt)
    {
        var h = SplitMix64.Hash(x, z, WorldGenerationConfig.Seed ^ salt);
        return (SplitMix64.Mix(h + 0x9E3779B97F4A7C15UL) >> 40) * (1f / (1 << 24));
    }
}
