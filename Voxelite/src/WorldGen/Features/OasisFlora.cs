using System;
using VoxelEngine.Chunks;
using VoxelEngine.Content;

namespace VoxelEngine.WorldGen.Features;

/// <summary>
/// The oasis's own ground cover (<see cref="OasisGenerator"/>): a dense undergrowth of tall grass, ferns, tall ferns,
/// bushes and patches of flowers over its green ring, thinning with the <see cref="OasisGenerator.Lushness"/> through
/// the fade into the open desert; a sparse tuft or fern on the sandy bank; and a few rock clusters of sandstone (mossy
/// cobble at the water's edge) seated on the bank and in the shallows, over a sandstone bed sealing any cave under the
/// pond and its banks. Its reeds and papyrus ride <see cref="ReedGenerator"/>
/// through <see cref="IsReedy"/> and <see cref="IsPapyrus"/>. Runs after the plain ground cover, so over the lush ground it clears the desert's
/// dead shrubs; a pure function of the column and the seed, so chunks agree without shared state.
/// </summary>
public static class OasisFlora
{
    private const int FloraSalt = 0x0A60;
    private const int KindSalt = 0x0A61;
    private const int FlowerSalt = 0x0A62;
    private const int RockSalt = 0x0A63;
    private const int ReedSalt = 0x0A64;
    private const int PapyrusSalt = 0x0A65;

    // The tallest a rock stands over the bank, and the shallows it may sit in
    private const int RockTall = 2;
    // The most a shallows rock rises over that through the water: the whole shallows depth it may sit in
    private const int OasisDepthReach = 2;
    // How far under the pond's deepest floor its sealed sandstone bed reaches
    private const int BedDepth = 3;
    private const float RockShallows = -1.5f;
    // How far into the pond the reeds stand
    private const float ReedReach = -2.5f;

    private static readonly ushort Grass = ContentRegistry.RequireBlock("grass").Id;
    private static readonly ushort Sand = ContentRegistry.RequireBlock("sand").Id;
    private static readonly ushort TallGrass = ContentRegistry.RequireBlock("tall_grass").Id;
    private static readonly ushort Fern = ContentRegistry.RequireBlock("fern").Id;
    private static readonly ushort TallFern = ContentRegistry.RequireBlock("tall_fern").Id;
    private static readonly ushort TallFernTop = ContentRegistry.RequireBlock("tall_fern_top").Id;
    private static readonly ushort Bush = ContentRegistry.RequireBlock("bush").Id;
    private static readonly ushort DeadShrub = ContentRegistry.RequireBlock("dead_shrub").Id;
    private static readonly ushort Sandstone = ContentRegistry.RequireBlock("sandstone").Id;
    private static readonly ushort CobbledSandstone = ContentRegistry.RequireBlock("cobbled_sandstone").Id;
    private static readonly ushort MossyCobblestone = ContentRegistry.RequireBlock("mossy_cobblestone").Id;

    private static readonly ushort[] Flowers =
    [
        ContentRegistry.RequireBlock("poppy").Id,
        ContentRegistry.RequireBlock("buttercup").Id,
        ContentRegistry.RequireBlock("cornflower").Id,
        ContentRegistry.RequireBlock("rose").Id,
    ];

    /// <summary>The plant kinds a lush column may grow, in the order <see cref="PlantAt"/> rolls them.</summary>
    public enum Kind : byte
    {
        /// <summary>Nothing.</summary>
        None,
        /// <summary>A tall-grass tuft.</summary>
        Grass,
        /// <summary>A fern.</summary>
        Fern,
        /// <summary>A two-block tall fern.</summary>
        TallFern,
        /// <summary>A leafy bush.</summary>
        Bush,
        /// <summary>A flower of the patch's kind.</summary>
        Flower,
    }

    /// <summary>
    /// Whether the column (x, z) is an oasis pond's reedy shallow: a pond column near the rim, in patches covering
    /// <see cref="WorldFeatureConfig.OasisReedShare"/> of the edge. <see cref="ReedGenerator"/> still checks the depth.
    /// </summary>
    public static bool IsReedy(int x, int z)
    {
        if (!OasisGenerator.TryGetSite(x, z, out var site)) return false;
        var edge = OasisGenerator.Edge(site, x, z);
        if (edge >= 0f || edge < ReedReach) return false;
        // Two-block patches, so the reeds stand in clumps with open water between
        var patch = Unit(x >> 1, z >> 1, ReedSalt, 0);
        return patch < WorldFeatureConfig.OasisReedShare;
    }

    /// <summary>Whether the reedy shallow (<see cref="IsReedy"/>) at column (x, z) grows papyrus instead of reeds: whole
    /// patches, <see cref="WorldFeatureConfig.OasisPapyrusShare"/> of them.</summary>
    public static bool IsPapyrus(int x, int z) =>
        Unit(x >> 1, z >> 1, PapyrusSalt, 0) < WorldFeatureConfig.OasisPapyrusShare && IsReedy(x, z);

    /// <summary>
    /// The plant a land column of <paramref name="site"/> grows, before the ground and air checks: on the green
    /// ground a roll under <see cref="WorldFeatureConfig.OasisFloraDensity"/> times the lushness, ferns and bushes
    /// toward the water and grass and flowers farther out; on the bank a sparse tuft or fern; nothing in the pond.
    /// </summary>
    public static Kind PlantAt(OasisGenerator.Site site, int x, int z)
    {
        var edge = OasisGenerator.Edge(site, x, z);
        if (edge < 0f) return Kind.None;
        var roll = Unit(x, z, FloraSalt, 0);
        if (OasisGenerator.IsBank(site, x, z))
        {
            if (roll >= WorldFeatureConfig.OasisBankFloraDensity) return Kind.None;
            return Unit(x, z, KindSalt, 0) < 0.6f ? Kind.Grass : Kind.Fern;
        }

        if (roll >= WorldFeatureConfig.OasisFloraDensity * OasisGenerator.Lushness(site, x, z)) return Kind.None;
        // Near the water the undergrowth is ferns and bushes; it opens into grass and flowers farther out
        var wet = 1f - MathUtils.SmoothStep(site.BankWidth(x, z), site.BankWidth(x, z) + site.GreenWidth(x, z), edge);
        var kind = Unit(x, z, KindSalt, 0);
        var flowerPatch = Unit(x >> 2, z >> 2, FlowerSalt, 0) < 0.35f;
        if (flowerPatch && kind < 0.45f) return Kind.Flower;
        if (kind < 0.2f + 0.2f * wet) return Kind.Fern;
        if (kind < 0.3f + 0.3f * wet) return Kind.TallFern;
        if (kind < 0.38f + 0.37f * wet) return Kind.Bush;
        return Kind.Grass;
    }

    /// <summary>
    /// Whether the column (x, z) of <paramref name="site"/> is a rock, and how tall over its ground: a cluster round a
    /// hashed center on the bank or in the shallows, the center up to <see cref="RockTall"/> high.
    /// </summary>
    public static bool TryGetRock(OasisGenerator.Site site, int x, int z, out int tall)
    {
        tall = 0;
        for (var dx = -1; dx <= 1; dx++)
        for (var dz = -1; dz <= 1; dz++)
        {
            if (!IsRockCenter(site, x + dx, z + dz)) continue;
            var center = dx == 0 && dz == 0;
            if (!center && Unit(x, z, RockSalt, 1) >= 0.4f) continue;
            tall = center && Unit(x, z, RockSalt, 2) < 0.5f ? RockTall : 1;
            return true;
        }
        return false;
    }

    private static bool IsRockCenter(OasisGenerator.Site site, int x, int z)
    {
        if (Unit(x, z, RockSalt, 0) >= WorldFeatureConfig.OasisRockChance) return false;
        var edge = OasisGenerator.Edge(site, x, z);
        return edge >= RockShallows && edge < site.BankWidth(x, z);
    }

    /// <summary>
    /// Stamps the oasis flora and rocks of every oasis reaching the chunk at (worldX0, worldY0, worldZ0): plants
    /// one (a tall fern two) over grass or sand into air or a dead shrub, rocks over the bank's ground or up out of the
    /// shallows to one over the water, into air, water or a plant.
    /// </summary>
    public static void Stamp(ushort[] blocks, ColumnData column, int worldX0, int worldY0, int worldZ0)
    {
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var wx = worldX0 + x;
            var wz = worldZ0 + z;
            if (!OasisGenerator.TryGetSite(wx, wz, out var site)) continue;
            var i2 = (x << Chunk.SizeShift) | z;
            var height = column.Heights[i2];
            SealBed(blocks, site, wx, wz, x, z, height, worldY0);

            if (TryGetRock(site, wx, wz, out var tall))
            {
                StampRock(blocks, site, wx, wz, x, z, height, tall, worldY0);
                continue;
            }

            var ly = height + 1 - worldY0;
            // ly == 0 puts the ground in the chunk below, out of reach of a pure per-chunk stamp
            if ((uint)ly >= Chunk.Size || ly == 0) continue;
            var ground = blocks[Chunk.Idx(x, ly - 1, z)];
            if (ground != Grass && ground != Sand) continue;
            var i = Chunk.Idx(x, ly, z);
            var cell = blocks[i];
            var lush = OasisGenerator.Lushness(site, wx, wz) >= 0.5f;
            // The lush ground grows no desert scrub
            if (cell == DeadShrub && lush) blocks[i] = cell = BlockType.Air;
            if (cell != BlockType.Air) continue;

            switch (PlantAt(site, wx, wz))
            {
                case Kind.Grass:
                    blocks[i] = TallGrass;
                    break;
                case Kind.Fern:
                    blocks[i] = Fern;
                    break;
                case Kind.TallFern:
                    // The top must land in this chunk's air; otherwise a plain fern
                    if (ly + 1 < Chunk.Size && blocks[Chunk.Idx(x, ly + 1, z)] == BlockType.Air)
                    {
                        blocks[i] = TallFern;
                        blocks[Chunk.Idx(x, ly + 1, z)] = TallFernTop;
                    }
                    else
                        blocks[i] = Fern;
                    break;
                case Kind.Bush:
                    // Bushes stand on the grass only
                    if (ground == Grass) blocks[i] = Bush;
                    break;
                case Kind.Flower:
                    if (ground == Grass) blocks[i] = Flowers[(int)(Unit(wx >> 2, wz >> 2, FlowerSalt, 1) * Flowers.Length)];
                    break;
            }
        }
    }

    // The sandstone bed under the pond, its banks and a block past them: any cave air there is filled, so no cave opens
    // under or beside the water and the raised-water seal has no gap to plug with stone
    private static void SealBed(ushort[] blocks, OasisGenerator.Site site, int wx, int wz, int x, int z, int height,
        int worldY0)
    {
        if (OasisGenerator.Edge(site, wx, wz) >= site.BankWidth(wx, wz) + 1f) return;
        var bottom = site.Surface - WorldFeatureConfig.OasisMaxDepth - BedDepth;
        for (var y = Math.Max(bottom, worldY0); y <= Math.Min(height, worldY0 + Chunk.Size - 1); y++)
        {
            var i = Chunk.Idx(x, y - worldY0, z);
            if (blocks[i] == BlockType.Air) blocks[i] = Sandstone;
        }
    }

    private static void StampRock(ushort[] blocks, OasisGenerator.Site site, int wx, int wz, int x, int z, int height,
        int tall, int worldY0)
    {
        // A rock in the shallows rises to stand one over the water
        var top = Math.Max(height + tall, Math.Min(height + tall + OasisDepthReach, site.Surface + 1));
        var mossy = OasisGenerator.Edge(site, wx, wz) < 0.5f;
        for (var y = Math.Max(height + 1, worldY0); y <= Math.Min(top, worldY0 + Chunk.Size - 1); y++)
        {
            var i = Chunk.Idx(x, y - worldY0, z);
            var cell = blocks[i];
            if (cell != BlockType.Air && !BlockType.IsFluid(cell) && !BlockType.IsReplaceableByPlacement(cell, 0)
                && cell != DeadShrub)
                continue;
            blocks[i] = mossy ? MossyCobblestone
                : Unit(wx, wz + y, RockSalt, 3) < 0.6f ? Sandstone : CobbledSandstone;
        }
    }

    /// <summary>
    /// Every world y <see cref="Stamp"/> can write over the chunk column: a plant at height + 1 and a tall fern's top
    /// at height + 2, a rock from height + 1 up to <see cref="RockTall"/> + <see cref="OasisDepthReach"/> over its
    /// ground, and the sealed bed from <see cref="BedDepth"/> under the deepest floor (the pond's floor and its banks
    /// stand at most <see cref="WorldFeatureConfig.OasisMaxDepth"/> + 1 off the surface) up to the ground.
    /// </summary>
    internal static StampBand WriteBand(ColumnData column) =>
        new(column.MinHeight - WorldFeatureConfig.OasisMaxDepth - 1 - BedDepth, column.MaxHeight + RockTall + OasisDepthReach);

    private static float Unit(int x, int z, int salt, int index) =>
        SplitMix64.Unit(SplitMix64.Hash(x, z, WorldGenerationConfig.Seed ^ salt), index);
}
