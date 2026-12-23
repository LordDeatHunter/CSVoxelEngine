using VoxelEngine.Chunks;
using VoxelEngine.Content;

namespace VoxelEngine.WorldGen.Features.Underground;

/// <summary>
/// Frostburn ore veins, the cooling metal: the same <see cref="OreNoiseLattice"/> deposits on a noise of their own
/// (seed offset 194), stamped over plain stone in a world-Y band
/// (<see cref="WorldGenerationConfig.FrostburnMinY"/>..<see cref="WorldGenerationConfig.FrostburnMaxY"/>) only under a
/// cold surface: scarce under the taiga (<see cref="WorldGenerationConfig.FrostburnThreshold"/>) and clearly richer under
/// the frozen wasteland (lowered by <see cref="WorldGenerationConfig.FrostburnFrozenShift"/>). The surface biome is the
/// column's own (<see cref="ColumnData.Biomes"/>), so <see cref="HasOre"/>, given that biome, equals what
/// <see cref="Stamp(ushort[], int, int, int, Biome[])"/> writes bit for bit across every seam. Dynamic worlds only (the
/// caller gates it, like the layered ores). A pure function of position, the column's biome and the seed; thread-safe:
/// the noise is read-only after its reseed.
/// </summary>
public static class FrostburnGenerator
{
    private static OpenSimplex2Batch VeinNoise = null!;

    /// <summary>Block this generator stamps.</summary>
    public static readonly ushort OreBlock;

    /// <summary>The one block the ore replaces: plain stone.</summary>
    private static readonly ushort HostBlock;

    static FrostburnGenerator()
    {
        Reseed();
        OreBlock = ContentRegistry.RequireBlock("frostburn_ore").Id;
        HostBlock = ContentRegistry.RequireBlock("stone").Id;
    }

    /// <summary>Builds the noise from the current seed (static constructor and <see cref="WorldSeed.Apply"/>).</summary>
    internal static void Reseed() =>
        VeinNoise = TerrainNoise.MakeBatchNoise(194, WorldGenerationConfig.FrostburnFrequency);

    /// <summary>Whether a chunk spanning <paramref name="lowerBoundY"/>..+<see cref="Chunk.Size"/> can hold any, so the
    /// caller may skip the stamp (bit-identical) outside the band.</summary>
    public static bool Overlaps(int lowerBoundY) =>
        lowerBoundY <= WorldGenerationConfig.FrostburnMaxY && lowerBoundY + Chunk.Size > WorldGenerationConfig.FrostburnMinY;

    /// <summary>Whether a column of <paramref name="surface"/> biome holds frostburn at all.</summary>
    public static bool IsColdSurface(Biome surface) => surface is Biome.Taiga or Biome.Frozen;

    /// <summary>Whether a stone cell (x, y, z) under a column of <paramref name="surface"/> biome is frostburn ore.</summary>
    public static bool HasOre(int x, int y, int z, Biome surface) =>
        IsColdSurface(surface) && y >= WorldGenerationConfig.FrostburnMinY && y <= WorldGenerationConfig.FrostburnMaxY
        && OreNoiseLattice.Exceeds(VeinNoise, x, y, z, WorldGenerationConfig.FrostburnThreshold + ShiftOf(surface));

    /// <summary>Replaces the stone cells of the chunk at world origin (x0, y0, z0) that lie in a vein under a cold
    /// column; <paramref name="columnBiomes"/> is the chunk column's <see cref="ColumnData.Biomes"/>.</summary>
    public static void Stamp(ushort[] blocks, int worldX0, int worldY0, int worldZ0, Biome[] columnBiomes) =>
        OreNoiseLattice.Stamp(blocks, VeinNoise, WorldGenerationConfig.FrostburnThreshold, worldX0, worldY0, worldZ0,
            new VeinRule(WorldGenerationConfig.FrostburnMinY - worldY0, WorldGenerationConfig.FrostburnMaxY - worldY0,
                columnBiomes));

    /// <summary><see cref="Stamp(ushort[], int, int, int, Biome[])"/> over the shared host scan (<see cref="OreVeins"/>):
    /// identical output, no host scan of its own.</summary>
    internal static void Stamp(ushort[] blocks, int worldX0, int worldY0, int worldZ0, Biome[] columnBiomes,
        OreHostScan hosts)
    {
        var minLocalY = WorldGenerationConfig.FrostburnMinY - worldY0;
        var maxLocalY = WorldGenerationConfig.FrostburnMaxY - worldY0;
        hosts.Stamp(blocks, VeinNoise, WorldGenerationConfig.FrostburnThreshold, worldX0, worldY0, worldZ0,
            new VeinRule(minLocalY, maxLocalY, columnBiomes), false, minLocalY, maxLocalY);
    }

    // The frozen wasteland's richer field; the taiga's is the plain threshold
    private static float ShiftOf(Biome surface) => surface == Biome.Frozen ? WorldGenerationConfig.FrostburnFrozenShift : 0f;

    /// <summary>The ore replaces stone only, inside the band (as chunk-local Y), under a cold column, its threshold
    /// lowered under the frozen wasteland.</summary>
    private readonly struct VeinRule(int minLocalY, int maxLocalY, Biome[] biomes) : IOreLatticeRule
    {
        public bool IsHost(ushort block, int localX, int localY, int localZ) =>
            localY >= minLocalY && localY <= maxLocalY && block == HostBlock
            && IsColdSurface(biomes[(localX << Chunk.SizeShift) | localZ]);

        public ushort Replacement(int worldX, int worldY, int worldZ) => OreBlock;

        public float ThresholdShift(int localX, int localY, int localZ) =>
            ShiftOf(biomes[(localX << Chunk.SizeShift) | localZ]);

        public float MinThresholdShift => WorldGenerationConfig.FrostburnFrozenShift;
    }
}
