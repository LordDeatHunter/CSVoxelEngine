using System;
using VoxelEngine.Chunks;
using VoxelEngine.Content;

namespace VoxelEngine.WorldGen.Features;

/// <summary>
/// Ankle-high stones: 1-3 small boxes sharing one air cell above the surface, each 4-8 texels in size
/// and randomly rotated about Y. Two scatters share the cell: the flint pile in rare patches (with a
/// rare obsidian stone, the pile's <see cref="BlockType.PileSecondaryItemId"/>), and, where no flint
/// lies, the commoner pile of the surface's own stone (<see cref="BlockType.SurfacePebblePileId"/>:
/// stone pebbles on rock and grass, sandstone ones on sand). A pure function of (x, z) like
/// TreeGenerator, so chunks agree without shared state. The visible count doubles as the yield,
/// recomputed from the same hash at break time, so no per-cell storage is needed.
/// </summary>
public static class PebbleGenerator
{
    private const int DensitySalt = 0x6E8B20;
    private const int CountSalt = 0x6E8B21;
    private const int VariantSalt = 0x6E8B22;
    private const int SizeSalt = 0x6E8B23;
    private const int AngleSalt = 0x6E8B24;
    private const int ObsidianSalt = 0x6E8B25;
    private const int StoneDensitySalt = 0x6E8B26;

    // True texels per block edge: block textures are 32x32 (see TextureAtlas).
    private const int TexelsPerBlock = 32;

    private static FastNoiseLite PatchNoise;
    private static FastNoiseLite StonePatchNoise;

    /// <summary>The flint pile this generator stamps in its rare patches; resolved once in the static constructor.</summary>
    public static readonly ushort PebbleBlock;

    static PebbleGenerator()
    {
        Reseed();
        PebbleBlock = ContentRegistry.RequireBlock("pebble").Id;
    }

    /// <summary>
    /// Builds the noises from the current <see cref="WorldGenerationConfig.Seed"/>: once from the
    /// static constructor, and again by <see cref="WorldSeed.Apply"/> while no worker thread runs.
    /// </summary>
    internal static void Reseed()
    {
        PatchNoise = TerrainGenerator.MakeNoise(61, WorldFeatureConfig.PebblePatchFrequency);
        StonePatchNoise = TerrainGenerator.MakeNoise(62, WorldFeatureConfig.StonePebblePatchFrequency);
    }

    /// <summary>
    /// Whether the surface column (x, z) grows pebbles, and how many stones share its cell.
    /// Rare low-frequency patches gate, then a density roll thins inside them;
    /// <paramref name="surfaceWeight"/> (the exposed surface's
    /// <see cref="BlockType.PebbleWeight"/>) scales that roll, so rock and gravel keep the
    /// patch's full density, grass gets a thinner scatter and sand none.
    /// </summary>
    public static bool TryGetPebble(int x, int z, float surfaceWeight, out int count)
    {
        count = 0;
        if (surfaceWeight <= 0f) return false;
        // The roll before the noise and the site lookups: it is a hash and fails most columns
        var roll = UnitHash(x, z, DensitySalt);
        var chance = WorldFeatureConfig.PebbleDensity * surfaceWeight;
        if (roll >= chance || PatchNoise.GetNoise(x, z) <= WorldFeatureConfig.PebblePatchThreshold
            || roll >= chance * TerrainErg.Retention(x, z) || FeatureExclusion.Intersects(x, z, x, z)) return false;
        count = CountAt(x, z);
        return true;
    }

    /// <summary>
    /// Whether the surface column (x, z) grows a pile of the surface's own stone: the stone scatter, broader patches and
    /// a denser roll than the flint's, so stone pebbles are the common sight and flint the find. <paramref name="surfaceWeight"/>
    /// is the surface's <see cref="BlockType.SurfacePebbleWeight"/>. The count is <see cref="CountAt"/>'s, like a flint pile.
    /// </summary>
    public static bool TryGetStonePebble(int x, int z, float surfaceWeight)
    {
        if (surfaceWeight <= 0f) return false;
        var roll = UnitHash(x, z, StoneDensitySalt);
        var chance = WorldFeatureConfig.StonePebbleDensity * surfaceWeight;
        return roll < chance && StonePatchNoise.GetNoise(x, z) > WorldFeatureConfig.StonePebblePatchThreshold
               && roll < chance * TerrainErg.Retention(x, z) && !FeatureExclusion.Intersects(x, z, x, z);
    }

    /// <summary>Visible stones in the cell at (x, z): 1-3. Also the yield on mining.</summary>
    public static int CountAt(int x, int z) => 1 + (int)(UnitHash(x, z, CountSalt) * 3f);

    /// <summary>
    /// Stones rendered for a pebble cell carrying this state byte: an explicit player-built
    /// pile reads back its packed total, while 0 — untouched worldgen, which never writes
    /// state — keeps the position-hash default above.
    /// </summary>
    public static int CountWithState(int x, int z, byte state, int max) =>
        TryDecode(state, max, out var total, out _) ? total : CountAt(x, z);

    /// <summary>
    /// Obsidian stones in the cell: the packed count for a player pile, or the ~1% hash roll
    /// per stone for untouched worldgen. Flint is always the total minus this.
    /// </summary>
    public static int ObsidianCountWithState(int x, int z, byte state, int max)
    {
        if (TryDecode(state, max, out _, out var obsidian))
            return obsidian;
        var count = 0;
        var natural = CountAt(x, z);
        for (var i = 0; i < natural; i++)
            if (IsObsidianAt(x, z, i)) count++;
        return count;
    }

    /// <summary>Whether this stone of a natural pile is obsidian: ~1% per rock, and about a third in Charred land
    /// (<see cref="WorldFeatureConfig.PebbleObsidianCharredChance"/>; the biome is classified only for the rolls between the
    /// two chances, so most stones never pay for it).</summary>
    public static bool IsObsidianAt(int x, int z, int i)
    {
        var roll = UnitHash(x, z, ObsidianSalt, i);
        if (roll < WorldFeatureConfig.PebbleObsidianChance) return true;
        return roll < WorldFeatureConfig.PebbleObsidianCharredChance
               && BiomeClassifier.BiomeWeights(x, z, out _, out _) == Biome.Charred;
    }

    /// <summary>Packs a player pile: total stones with that many obsidian among them.</summary>
    public static byte StateFor(int total, int obsidian) => (byte)(total + (obsidian << 2));

    /// <summary>Unpacks an explicit pile state; false for worldgen 0 and malformed values. A pile of at most
    /// <see cref="PackedMax"/> stones packs its total in the low two bits and its secondary stones over them; a bigger pile
    /// (a <c>stackMax</c> over that) mixes in no second rock and the whole byte is its total, which
    /// <see cref="StateFor"/> writes the same way for a secondary of 0.</summary>
    public static bool TryDecode(byte state, int max, out int total, out int obsidian)
    {
        if (max > PackedMax)
        {
            total = state;
            obsidian = 0;
            return total >= 1 && total <= max;
        }
        total = state & 3;
        obsidian = state >> 2;
        return total >= 1 && total <= max && obsidian >= 0 && obsidian <= total;
    }

    /// <summary>The most stones a pile whose state packs a secondary count can hold.</summary>
    public const int PackedMax = 3;

    /// <summary>Layout rotation (0-3 quarter turns) so same-count neighbors don't look identical.</summary>
    public static int VariantAt(int x, int z) => (int)(LayoutHash(x, z, VariantSalt) * 4f);

    /// <summary>
    /// Stamps pebbles onto the surface: one block above the heightmap, into air only, and only
    /// over an exposed surface that admits them (a carve below leaves the cell empty instead of
    /// floating): the flint pile where its <see cref="BlockType.PebbleWeight"/> roll lands, else the
    /// surface's own stone pile where its <see cref="BlockType.SurfacePebbleWeight"/> roll does. Runs
    /// on a generation worker thread, after the trees.
    /// </summary>
    public static void Stamp(ushort[] blocks, ColumnData column, int worldX0, int worldY0, int worldZ0)
    {
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var height = column.Heights[(x << Chunk.SizeShift) | z];
            var ly = height + 1 - worldY0;
            if ((uint)ly >= Chunk.Size) continue;
            // ly == 0 puts the ground in the chunk below, out of reach of a pure per-chunk
            // stamp; skip it like FlowerGenerator rather than guess the surface material
            if (ly == 0) continue;

            var i = Chunk.Idx(x, ly, z);
            if (blocks[i] != BlockType.Air) continue;
            var pile = PileAt(worldX0 + x, worldZ0 + z, blocks[Chunk.Idx(x, ly - 1, z)]);
            if (pile == BlockType.Air) continue;
            // Wet columns stay bare: the cell above a sea, lake or river bed is water, not air.
            // Every test is pure, so the order is free: the cheap chunk-local tests run first and
            // the water level, a noise read, waits for a column they admit.
            if (TerrainGenerator.IsWaterColumn(worldX0 + x, worldZ0 + z, height)) continue;
            blocks[i] = pile;
        }
    }

    /// <summary>
    /// The pile the surface column (x, z) grows over <paramref name="surface"/>: the flint pile where its scatter lands,
    /// else the surface's own stone pile where the stone scatter does, else air. The stone scatter is
    /// <see cref="WorldGenProfile.Dynamic"/> only: a Legacy world keeps its frozen generation.
    /// </summary>
    public static ushort PileAt(int x, int z, ushort surface)
    {
        if (TryGetPebble(x, z, BlockType.PebbleWeightOf(surface), out _)) return PebbleBlock;
        var stone = BlockType.SurfacePebblePileOf(surface);
        return stone != BlockType.Air && WorldSeed.Profile == WorldGenProfile.Dynamic
               && TryGetStonePebble(x, z, BlockType.SurfacePebbleWeightOf(surface))
            ? stone
            : BlockType.Air;
    }

    /// <summary>
    /// Every world y <see cref="Stamp"/> can write in this chunk column: it writes only the cell at
    /// <c>ly = height + 1 - worldY0</c>, one above a column height, so the band is
    /// <see cref="StampBand.AboveSurface"/>.
    /// </summary>
    internal static StampBand WriteBand(ColumnData column) => StampBand.AboveSurface(column);

    /// <summary>
    /// Cell-local center of one stone's slot. Base layouts are defined once, then rotated by
    /// the variant; the stone itself is a SizeAt cube on that center, spun by AngleAt.
    /// </summary>
    public static void GetCenter(int count, int variant, int i, out float cx, out float cz)
    {
        (cx, cz) = (count, i) switch
        {
            (1, _) => (0.5f, 0.5f),
            (2, 0) => (0.27f, 0.27f),
            (2, _) => (0.73f, 0.73f),
            (3, 0) => (0.22f, 0.71f),
            (3, 1) => (0.725f, 0.725f),
            (3, _) => (0.46f, 0.24f),
            // The bigger piles (a stackMax over three): a loose ring with one stone toward the middle
            (4, 0) => (0.24f, 0.26f),
            (4, 1) => (0.74f, 0.22f),
            (4, 2) => (0.76f, 0.72f),
            (4, _) => (0.27f, 0.75f),
            (5, 0) => (0.2f, 0.22f),
            (5, 1) => (0.78f, 0.2f),
            (5, 2) => (0.8f, 0.78f),
            (5, 3) => (0.22f, 0.8f),
            (5, _) => (0.5f, 0.5f),
            (_, 0) => (0.2f, 0.2f),
            (_, 1) => (0.55f, 0.18f),
            (_, 2) => (0.82f, 0.42f),
            (_, 3) => (0.78f, 0.8f),
            (_, 4) => (0.38f, 0.8f),
            _ => (0.3f, 0.5f),
        };

        for (var r = 0; r < (variant & 3); r++)
            (cx, cz) = (1f - cz, cx);
    }

    /// <summary>Edge length of one stone, in blocks: an integer 4-8 true texels, the largest stone a little smaller in a
    /// pile of more than three, so a big pile's stones do not run into each other.</summary>
    public static float SizeAt(int x, int z, int i, int count = 1)
    {
        var maxTexels = count > PackedMax ? WorldFeatureConfig.PebbleMaxSizeTexels - 2 : WorldFeatureConfig.PebbleMaxSizeTexels;
        var range = maxTexels - WorldFeatureConfig.PebbleMinSizeTexels + 1;
        return (WorldFeatureConfig.PebbleMinSizeTexels + (int)(LayoutHash(x, z, SizeSalt, i) * range)) / (float)TexelsPerBlock;
    }

    /// <summary>Spin of one stone about Y, in radians.</summary>
    public static float AngleAt(int x, int z, int i) => LayoutHash(x, z, AngleSalt, i) * MathF.Tau;

    // A pile's layout (its rotation, each stone's size and spin) is cosmetic and keyed by position alone, not the seed,
    // so a worldgen-free client draws every pile as the server's would be; what a pile holds stays seed-keyed (UnitHash)
    private static float LayoutHash(int x, int z, int salt, int i = 0)
    {
        var h = SplitMix64.Hash(x, z, salt + i * 0x9E37);
        return (SplitMix64.Mix(h + 0x9E3779B97F4A7C15UL) >> 40) * (1f / (1 << 24));
    }

    private static float UnitHash(int x, int z, int salt, int i = 0)
    {
        var h = SplitMix64.Hash(x, z, WorldGenerationConfig.Seed ^ (salt + i * 0x9E37));
        return (SplitMix64.Mix(h + 0x9E3779B97F4A7C15UL) >> 40) * (1f / (1 << 24));
    }
}
