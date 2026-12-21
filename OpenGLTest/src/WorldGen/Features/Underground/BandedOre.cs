using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Caves;

namespace VoxelEngine.WorldGen.Features.Underground;

/// <summary>
/// One ore laid the way tin, fireclay, lead, silver and gold are: <see cref="OreNoiseLattice"/> deposits on a noise of
/// its own, inside an absolute world-Y band (<see cref="MinY"/>..<see cref="MaxY"/>), stamped over plain stone only,
/// with its threshold shifted per cave biome (<see cref="Richness"/>). A pure function of world position and seed, so
/// <see cref="HasOre(int, int, int, CaveBiome)"/> equals what <see cref="Stamp"/> writes. Thread-safe once built:
/// <see cref="Reseed"/> runs only from <see cref="WorldSeed.Apply"/>, before any worker generates.
/// </summary>
internal sealed class BandedOre
{
    private readonly int _seedOffset;
    private readonly float _frequency;
    private readonly ushort _hostBlock;
    private OpenSimplex2Batch _veinNoise = null!;

    /// <summary>An ore <paramref name="oreBlock"/> in stone over Y <paramref name="minY"/>..<paramref name="maxY"/>, on a
    /// noise of seed offset <paramref name="seedOffset"/> and <paramref name="frequency"/>, where the lattice field
    /// exceeds <paramref name="threshold"/> plus the cell's cave biome shift.</summary>
    public BandedOre(string oreBlock, int seedOffset, float frequency, float threshold, int minY, int maxY,
        CaveRichness richness)
    {
        _seedOffset = seedOffset;
        _frequency = frequency;
        Threshold = threshold;
        MinY = minY;
        MaxY = maxY;
        Richness = richness;
        OreBlock = ContentRegistry.RequireBlock(oreBlock).Id;
        _hostBlock = ContentRegistry.RequireBlock("stone").Id;
        Reseed();
    }

    /// <summary>The block this ore stamps.</summary>
    public ushort OreBlock { get; }

    /// <summary>Lowest world Y it lies at.</summary>
    public int MinY { get; }

    /// <summary>Highest world Y it lies at.</summary>
    public int MaxY { get; }

    /// <summary>The lattice threshold of a plain cell.</summary>
    public float Threshold { get; }

    /// <summary>How the threshold shifts per cave biome (CB-2).</summary>
    public CaveRichness Richness { get; }

    /// <summary>Builds the noise from the current seed.</summary>
    public void Reseed() => _veinNoise = TerrainNoise.MakeBatchNoise(_seedOffset, _frequency);

    /// <summary>Whether a chunk spanning <paramref name="lowerBoundY"/>..+<see cref="Chunk.Size"/> can hold any of it,
    /// so a caller may skip the stamp (bit-identical) for a chunk wholly outside the band.</summary>
    public bool Overlaps(int lowerBoundY) => lowerBoundY <= MaxY && lowerBoundY + Chunk.Size > MinY;

    /// <summary>Whether the cell, of cave biome <paramref name="caveBiome"/>, is this ore.</summary>
    public bool HasOre(int x, int y, int z, CaveBiome caveBiome = CaveBiome.Plain) =>
        y >= MinY && y <= MaxY
        && OreNoiseLattice.Exceeds(_veinNoise, x, y, z, Threshold + Richness.ShiftOf(caveBiome));

    /// <summary>Replaces stone cells inside the band and a vein blob with the ore; nothing else is touched.
    /// <paramref name="caves"/> is the chunk's cave biome map, null when every cell is plain.</summary>
    public void Stamp(ushort[] blocks, int worldX0, int worldY0, int worldZ0, CaveBiomeMap? caves) =>
        OreNoiseLattice.Stamp(blocks, _veinNoise, Threshold, worldX0, worldY0, worldZ0,
            new VeinRule(MinY - worldY0, MaxY - worldY0, _hostBlock, OreBlock, Richness, caves?.Cells));

    /// <summary><see cref="Stamp(ushort[], int, int, int, CaveBiomeMap)"/> over the shared host scan
    /// (<see cref="OreVeins"/>): identical output, no host scan of its own.</summary>
    public void Stamp(ushort[] blocks, int worldX0, int worldY0, int worldZ0, CaveBiomeMap? caves, OreHostScan hosts) =>
        hosts.Stamp(blocks, _veinNoise, Threshold, worldX0, worldY0, worldZ0,
            new VeinRule(MinY - worldY0, MaxY - worldY0, _hostBlock, OreBlock, Richness, caves?.Cells),
            false, MinY - worldY0, MaxY - worldY0);

    /// <summary>The ore replaces stone only, inside the band (bounds as chunk-local Y), its threshold shifted by each
    /// cell's cave biome (null: all plain).</summary>
    private readonly struct VeinRule(int minLocalY, int maxLocalY, ushort host, ushort ore, CaveRichness richness,
        byte[]? biomes) : IOreLatticeRule
    {
        public bool IsHost(ushort block, int localX, int localY, int localZ)
            => localY >= minLocalY && localY <= maxLocalY && block == host;

        public ushort Replacement(int worldX, int worldY, int worldZ) => ore;

        public float ThresholdShift(int localX, int localY, int localZ) =>
            biomes is null ? 0f : richness.ShiftOf((CaveBiome)biomes[Chunk.Idx(localX, localY, localZ)]);

        public float MinThresholdShift => biomes is null ? 0f : richness.MinShift;
    }
}
