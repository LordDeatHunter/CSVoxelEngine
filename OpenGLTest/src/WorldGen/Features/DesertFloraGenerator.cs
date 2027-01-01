using System;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Desert;
using VoxelEngine.WorldGen.DesertHollows;

namespace VoxelEngine.WorldGen.Features;

/// <summary>Pure seeded desert plants on generated Dynamic desert sand, keyed to the desert's life zones
/// (<see cref="DesertZones"/>): nothing grows on dead sand, the plain desert keeps sparse clumps of small cacti and
/// desert flowers, and a lively stretch fills in with ground cover (dry grass, one-color wildflower patches, shrubs,
/// small and barrel cacti, agaves). Bones lie on the open sand between them (a bleached skull or a scatter of
/// bones, both mined for one to three bones), thickest on the dead sand.</summary>
public static class DesertFloraGenerator
{
    private const int ClumpSalt = 0x44464C52; // DFLR
    private const int PlantSalt = 0x4446504C; // DFPL
    private const int BlossomSalt = 0x4446424C; // DFBL
    private const int BonesSalt = 0x4446424E; // DFBN
    private const int CoverSalt = 0x44464356; // DFCV
    private const int PatchSalt = 0x44465054; // DFPT

    private static readonly PlantClumpSpec Clumps = new(
        WorldFeatureConfig.DesertFloraCellShift,
        WorldFeatureConfig.DesertFloraRadius,
        WorldFeatureConfig.DesertFloraJitter,
        WorldFeatureConfig.DesertFloraMinMembers,
        WorldFeatureConfig.DesertFloraClumpChance,
        WorldFeatureConfig.DesertFloraEdgeDensity,
        ClumpSalt);
    private static readonly Func<int, int, bool> DesertCenter = static (x, z) =>
        TerrainGenerator.FloraBiomeAt(x, z) == Biome.Desert;

    public static readonly ushort SmallCactusBlock = ContentRegistry.RequireBlock("small_cactus").Id;
    public static readonly ushort CactusFlowerBlock = ContentRegistry.RequireBlock("cactus_flower").Id;
    public static readonly ushort DesertFlowerBlock = ContentRegistry.RequireBlock("desert_flower").Id;
    public static readonly ushort SkullBlock = ContentRegistry.RequireBlock("bleached_skull").Id;
    public static readonly ushort BonesBlock = ContentRegistry.RequireBlock("bone_pile").Id;
    public static readonly ushort DryGrassBlock = ContentRegistry.RequireBlock("dry_grass").Id;
    public static readonly ushort ShrubBlock = ContentRegistry.RequireBlock("desert_shrub").Id;
    public static readonly ushort BarrelCactusBlock = ContentRegistry.RequireBlock("barrel_cactus").Id;
    public static readonly ushort AgaveBlock = ContentRegistry.RequireBlock("agave").Id;

    /// <summary>The wildflowers a lively patch may be: each patch is one of these colors.</summary>
    public static readonly ushort[] WildflowerBlocks =
    [
        DesertFlowerBlock,
        ContentRegistry.RequireBlock("globemallow").Id,
        ContentRegistry.RequireBlock("lupine").Id,
        ContentRegistry.RequireBlock("desert_marigold").Id,
    ];

    /// <summary>The surface blocks a desert plant or bone may stand on: the desert's sand and its red sand.</summary>
    public static readonly ushort[] GroundBlocks = [TerrainGenerator.SandBlock, TerrainGenerator.RedSandBlock];

    /// <summary>Candidate kind before the actual generated biome, ground, air and water checks.</summary>
    internal static ushort CandidateAt(int x, int z)
    {
        var plant = RetainedCandidateAt(x, z);
        return plant != BlockType.Air && !FeatureExclusion.Intersects(x, z, x, z) ? plant : BlockType.Air;
    }

    /// <summary>The bones a column of open sand holds, if any: a rare roll, thicker on dead sand, a skull for <see
    /// cref="WorldFeatureConfig.DesertSkullShare"/> of them and a scatter of bones otherwise. Pure; the stamp places
    /// it only where no plant goes and still checks actual biome, ground, air and water.</summary>
    internal static ushort BonesAt(int x, int z)
    {
        if (WorldSeed.Profile != WorldGenProfile.Dynamic) return BlockType.Air;
        var hash = SplitMix64.Hash(x, z, WorldGenerationConfig.Seed ^ BonesSalt);
        var roll = SplitMix64.Unit(hash, 0);
        var maxChance = WorldFeatureConfig.DesertBonesChance * DesertConfig.DeadBonesBoost;
        if (roll >= maxChance || FeatureExclusion.Intersects(x, z, x, z)) return BlockType.Air;
        var deadness = 1f - DesertZones.FloraShare(DesertZones.Life(x, z));
        var chance = WorldFeatureConfig.DesertBonesChance * (1f + (DesertConfig.DeadBonesBoost - 1f) * deadness);
        if (roll >= chance) return BlockType.Air;
        return SplitMix64.Unit(hash, 1) < WorldFeatureConfig.DesertSkullShare ? SkullBlock : BonesBlock;
    }

    /// <summary>The plant a column's rolls choose, after the separate hard-core gate: none on dead sand, the
    /// clumps' small cactus or flower, else a lively stretch's ground cover. Pure, but not a complete placement
    /// verdict: the stamp still checks actual biome, ground, air and water.</summary>
    internal static ushort RetainedCandidateAt(int x, int z)
    {
        if (WorldSeed.Profile != WorldGenProfile.Dynamic) return BlockType.Air;
        var plantRoll = SplitMix64.Unit(SplitMix64.Hash(x, z, WorldGenerationConfig.Seed ^ PlantSalt), 0);
        var coverHash = SplitMix64.Hash(x, z, WorldGenerationConfig.Seed ^ CoverSalt);
        var coverRoll = SplitMix64.Unit(coverHash, 0);
        // Cheap rolls first: most columns hold nothing whatever the life
        var clumpCeiling = WorldFeatureConfig.SmallCactusChance + WorldFeatureConfig.DesertFlowerChance;
        if (plantRoll >= clumpCeiling && coverRoll >= DesertConfig.LivelyCoverChance) return BlockType.Air;

        var life = DesertZones.Life(x, z);
        var flora = DesertZones.FloraShare(life);
        if (flora <= 0f) return BlockType.Air;

        if (plantRoll < clumpCeiling * flora
            && PlantClumps.TryGetMember(Clumps, WorldGenerationConfig.Seed, x, z, DesertCenter, out _, out _))
        {
            if (plantRoll < WorldFeatureConfig.SmallCactusChance * flora) return SmallCactusBlock;
            return DesertFlowerBlock;
        }

        var lively = DesertZones.LivelyShare(life);
        if (coverRoll >= DesertConfig.LivelyCoverChance * lively) return BlockType.Air;
        if (TerrainGenerator.FloraBiomeAt(x, z) != Biome.Desert) return BlockType.Air;
        return CoverKind(x, z, SplitMix64.Unit(coverHash, 1));
    }

    // The weighted ground-cover kind; a wildflower takes its patch's one color
    private static ushort CoverKind(int x, int z, float pick)
    {
        var weights = DesertConfig.LivelyCoverWeights;
        var total = 0f;
        foreach (var w in weights) total += w;
        pick *= total;
        var kind = 0;
        while (kind < weights.Length - 1 && pick >= weights[kind])
        {
            pick -= weights[kind];
            kind++;
        }
        return kind switch
        {
            0 => DryGrassBlock,
            1 => WildflowerAt(x, z),
            2 => ShrubBlock,
            3 => SmallCactusBlock,
            4 => BarrelCactusBlock,
            _ => AgaveBlock,
        };
    }

    /// <summary>The wildflower color of the patch (x, z) lies in: the nearest jittered patch center of the
    /// 2^<see cref="DesertConfig.FlowerPatchCellShift"/> cells around it, so the patches are round-ish, one color
    /// each and never cut at a cell or chunk border.</summary>
    internal static ushort WildflowerAt(int x, int z)
    {
        var shift = DesertConfig.FlowerPatchCellShift;
        var span = 1 << shift;
        var cellX = x >> shift;
        var cellZ = z >> shift;
        var best = long.MaxValue;
        var color = 0UL;
        for (var dx = -1; dx <= 1; dx++)
        for (var dz = -1; dz <= 1; dz++)
        {
            var h = SplitMix64.Hash(cellX + dx, cellZ + dz, WorldGenerationConfig.Seed ^ PatchSalt);
            long cx = ((cellX + dx) << shift) + (int)(SplitMix64.Mix(h + 1) % (ulong)span);
            long cz = ((cellZ + dz) << shift) + (int)(SplitMix64.Mix(h + 2) % (ulong)span);
            var d = (cx - x) * (cx - x) + (cz - z) * (cz - z);
            if (d >= best) continue;
            best = d;
            color = SplitMix64.Mix(h + 3);
        }
        return WildflowerBlocks[(int)(color % (ulong)WildflowerBlocks.Length)];
    }

    // A desert hollow's basin grows a few dry shrubs and tufts and nothing else
    private static ushort HollowPlantAt(int x, int z)
    {
        var hash = SplitMix64.Hash(x, z, WorldGenerationConfig.Seed ^ CoverSalt);
        return SplitMix64.Unit(hash, 0) >= DesertHollowConfig.ShrubChance ? BlockType.Air
            : SplitMix64.Unit(hash, 1) < 0.55f ? DryGrassBlock : ShrubBlock;
    }

    /// <summary>Seeded blossom decision; the stamp still requires a real cactus beneath it.</summary>
    internal static bool BlossomsAt(int x, int z) =>
        SplitMix64.Unit(SplitMix64.Hash(x, z, WorldGenerationConfig.Seed ^ BlossomSalt), 0)
        < WorldFeatureConfig.CactusFlowerChance * DesertZones.FloraShare(DesertZones.Life(x, z));

    /// <summary>Whether a block is ground a desert plant or bone stands on (<see cref="GroundBlocks"/>).</summary>
    public static bool IsGround(ushort block) => Array.IndexOf(GroundBlocks, block) >= 0;

    /// <summary>Writes only into local air over actual dry Desert sand; a blossom needs its newly
    /// written cactus in this same y chunk, so no upper flower can float across a chunk boundary.</summary>
    public static void Stamp(ushort[] blocks, ColumnData column, int worldX0, int worldY0, int worldZ0)
    {
        if (WorldSeed.Profile != WorldGenProfile.Dynamic) return;
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var columnIndex = (x << Chunk.SizeShift) | z;
            if (column.Biomes[columnIndex] != Biome.Desert) continue;
            var height = column.Heights[columnIndex];
            var ly = height + 1 - worldY0;
            if (ly < 1 || ly >= Chunk.Size) continue;
            var hollow = DesertHollowSites.At(worldX0 + x, worldZ0 + z)?.GroundAt(worldX0 + x, worldZ0 + z) ?? HollowGround.None;
            if (hollow == HollowGround.None && TerrainGenerator.IsBeachHeight(height)) continue;
            if (!IsGround(blocks[Chunk.Idx(x, ly - 1, z)]) || blocks[Chunk.Idx(x, ly, z)] != BlockType.Air)
                continue;
            if (!SurfaceClearance.Allows(height, 1)) continue;
            var worldX = worldX0 + x;
            var worldZ = worldZ0 + z;
            // The oasis's green ring carries its own flora (OasisFlora), never desert scatter
            if (OasisGenerator.IsOasis(worldX, worldZ)) continue;
            if (hollow != HollowGround.None)
            {
                if (hollow == HollowGround.Basin) blocks[Chunk.Idx(x, ly, z)] = HollowPlantAt(worldX, worldZ);
                continue;
            }
            var plant = CandidateAt(worldX, worldZ);
            if (plant == BlockType.Air) plant = BonesAt(worldX, worldZ);
            if (plant == BlockType.Air || TerrainGenerator.IsWaterColumn(worldX, worldZ, height)) continue;

            blocks[Chunk.Idx(x, ly, z)] = plant;
            if (plant != SmallCactusBlock || ly + 1 >= Chunk.Size
                || !SurfaceClearance.Allows(height, 2)
                || blocks[Chunk.Idx(x, ly + 1, z)] != BlockType.Air)
                continue;
            if (BlossomsAt(worldX, worldZ))
                blocks[Chunk.Idx(x, ly + 1, z)] = CactusFlowerBlock;
        }
    }

    /// <summary>Both the surface plant and the compact flower immediately above a cactus.</summary>
    internal static StampBand WriteBand(ColumnData column) =>
        new(column.MinHeight + 1, column.MaxHeight + 2);
}
