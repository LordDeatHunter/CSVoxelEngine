using System;
using VoxelEngine.Chunks;
using VoxelEngine.Content;

namespace VoxelEngine.WorldGen.Features.Underground;

/// <summary>
/// One ore of a land: <see cref="OreNoiseLattice"/> deposits on a noise of its own, stamped over plain stone in an
/// absolute world-Y band (<see cref="MinY"/>..<see cref="MaxY"/>), only under columns of its own surface biomes and at a
/// threshold of its own under each (a <see cref="BandedOre"/> follows the cave biomes instead). The surface biome is the
/// column's own (<see cref="ColumnData.Biomes"/>), so <see cref="HasOre"/>, given that biome, equals what
/// <see cref="Stamp(ushort[], int, int, int, Biome[])"/> writes bit for bit across every seam. A pure function of position,
/// the column's biome and the seed. Thread-safe once built: <see cref="Reseed"/> runs only from
/// <see cref="WorldSeed.Apply"/>, before any worker generates.
/// </summary>
internal sealed class BiomeOre
{
    // The shift of a biome that holds none: no lattice value passes the threshold plus it
    private const float Never = 2f;

    private readonly int _seedOffset;
    private readonly float _frequency;
    private readonly float _threshold;
    private readonly float _minShift;
    private readonly float[] _shifts;
    private readonly ushort _hostBlock;
    private OpenSimplex2Batch _veinNoise = null!;

    /// <summary>An ore <paramref name="oreBlock"/> in stone over Y <paramref name="minY"/>..<paramref name="maxY"/>, on a
    /// noise of seed offset <paramref name="seedOffset"/> and <paramref name="frequency"/>, where the lattice field exceeds
    /// <paramref name="threshold"/> plus the shift of the column's biome in <paramref name="biomes"/> (negative is richer);
    /// a biome not listed holds none.</summary>
    public BiomeOre(string oreBlock, int seedOffset, float frequency, float threshold, int minY, int maxY,
        params (Biome Biome, float Shift)[] biomes)
    {
        _seedOffset = seedOffset;
        _frequency = frequency;
        _threshold = threshold;
        MinY = minY;
        MaxY = maxY;
        _shifts = new float[Enum.GetValues<Biome>().Length];
        Array.Fill(_shifts, Never);
        _minShift = Never;
        foreach (var (biome, shift) in biomes)
        {
            _shifts[(int)biome] = shift;
            _minShift = Math.Min(_minShift, shift);
        }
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

    /// <summary>Builds the noise from the current seed.</summary>
    public void Reseed() => _veinNoise = TerrainNoise.MakeBatchNoise(_seedOffset, _frequency);

    /// <summary>Whether a chunk spanning <paramref name="lowerBoundY"/>..+<see cref="Chunk.Size"/> can hold any, so the
    /// caller may skip the stamp (bit-identical) outside the band.</summary>
    public bool Overlaps(int lowerBoundY) => lowerBoundY <= MaxY && lowerBoundY + Chunk.Size > MinY;

    /// <summary>Whether a column of <paramref name="surface"/> biome holds this ore at all.</summary>
    public bool LiesUnder(Biome surface) => _shifts[(int)surface] < Never;

    /// <summary>Whether a stone cell (x, y, z) under a column of <paramref name="surface"/> biome is this ore.</summary>
    public bool HasOre(int x, int y, int z, Biome surface) =>
        LiesUnder(surface) && y >= MinY && y <= MaxY
        && OreNoiseLattice.Exceeds(_veinNoise, x, y, z, _threshold + _shifts[(int)surface]);

    /// <summary>Replaces the stone cells of the chunk at world origin (x0, y0, z0) that lie in a vein under a column of
    /// its biomes; <paramref name="columnBiomes"/> is the chunk column's <see cref="ColumnData.Biomes"/>.</summary>
    public void Stamp(ushort[] blocks, int worldX0, int worldY0, int worldZ0, Biome[] columnBiomes) =>
        OreNoiseLattice.Stamp(blocks, _veinNoise, _threshold, worldX0, worldY0, worldZ0,
            new VeinRule(this, worldY0, columnBiomes));

    /// <summary><see cref="Stamp(ushort[], int, int, int, Biome[])"/> over the shared host scan (<see cref="OreVeins"/>):
    /// identical output, no host scan of its own.</summary>
    public void Stamp(ushort[] blocks, int worldX0, int worldY0, int worldZ0, Biome[] columnBiomes, OreHostScan hosts) =>
        hosts.Stamp(blocks, _veinNoise, _threshold, worldX0, worldY0, worldZ0,
            new VeinRule(this, worldY0, columnBiomes), false, MinY - worldY0, MaxY - worldY0);

    /// <summary>The ore replaces stone only, inside the band, under a column of its biomes, its threshold shifted by
    /// each column's biome.</summary>
    private readonly struct VeinRule(BiomeOre ore, int worldY0, Biome[] biomes) : IOreLatticeRule
    {
        public bool IsHost(ushort block, int localX, int localY, int localZ) =>
            block == ore._hostBlock && worldY0 + localY >= ore.MinY && worldY0 + localY <= ore.MaxY
            && ore.LiesUnder(biomes[(localX << Chunk.SizeShift) | localZ]);

        public ushort Replacement(int worldX, int worldY, int worldZ) => ore.OreBlock;

        public float ThresholdShift(int localX, int localY, int localZ) =>
            ore._shifts[(int)biomes[(localX << Chunk.SizeShift) | localZ]];

        public float MinThresholdShift => ore._minShift;
    }
}
