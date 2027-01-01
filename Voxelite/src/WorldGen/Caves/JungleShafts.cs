using System;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Trees;

namespace VoxelEngine.WorldGen.Caves;

/// <summary>
/// The jungle's leaf-covered shafts (Dynamic only): near-vertical holes that drop from a jungle's surface into
/// its tube caves (<see cref="CaveBiome.JungleEcho"/>). At most one per
/// <see cref="WorldGenerationConfig.JungleShaftCellBlocks"/> cell, at a hashed site kept with
/// <see cref="WorldGenerationConfig.JungleShaftChance"/> where the site's column is dry jungle high enough, clear of
/// every <see cref="FeatureExclusion"/> footprint. A shaft is a round hole of a hashed radius that wobbles with
/// height, drifts a few blocks sideways over its fall and opens into a wider bell at its foot; its mouth, the
/// columns' own top cells, is capped by persistent mahogany leaves on most cells, with jungle vines hanging under
/// some of them. The site stays well inside its cell, so a cell's shaft is the only one a column can meet.
/// <para>
/// A pure function of position, the seed and the profile: <see cref="CellAt"/> is the one rule, read by the chunk
/// stamp and the tests alike, from the column's own top. Sites are cached by cell, seed and profile, all pure keys.
/// </para>
/// </summary>
internal static class JungleShafts
{
    private const int Cell = WorldGenerationConfig.JungleShaftCellBlocks;
    private const int Bell = WorldGenerationConfig.JungleShaftBellBlocks;
    private const ulong SiteSalt = 0x4A534854UL;  // JSHT
    private const ulong CoverSalt = 0x4A534356UL; // JSCV
    private const ulong VineSalt = 0x4A535649UL;  // JSVI

    // The widest a shaft gets: its largest radius, wobble and bell plus the drift, so a site this far inside its
    // cell keeps every shaft cell in the cell
    private const int Margin = (int)(WorldGenerationConfig.JungleShaftMaxRadius + WorldGenerationConfig.JungleShaftWobble)
                               + 2 + WorldGenerationConfig.JungleShaftDrift + 2;

    /// <summary>What a shaft makes of one cell.</summary>
    internal enum Kind : byte
    {
        /// <summary>Not part of a shaft: left as it is.</summary>
        None,
        /// <summary>Carved open.</summary>
        Air,
        /// <summary>A persistent leaf of the cap over the mouth.</summary>
        Cover,
        /// <summary>A jungle vine hanging under the cap.</summary>
        Vine,
    }

    private readonly record struct Site(bool Exists, int X, int Z, int TopY, int BottomY, float Radius, float DriftX,
        float DriftZ, float Phase);

    private static readonly GenerationalCache<(int X, int Z, int Seed, WorldGenProfile Profile), Site> Sites = new(
        WorldGenerationConfig.JungleShaftCacheCapacity, WorldGenerationConfig.JungleShaftCacheGenerations);

    private static readonly Func<(int X, int Z, int Seed, WorldGenProfile Profile), Site> BuildFor = Build;

    private static readonly ushort CoverBlock = ContentRegistry.RequireBlock("mahogany_leaves").Id;
    private static readonly ushort VineBlock = ContentRegistry.RequireBlock("jungle_vine").Id;
    private static readonly byte CoverState = LeafState.Encode(LeafState.MaxHydration, persistent: true);

    private static int CellOf(int coord) => MathUtils.FloorDiv(coord, Cell);

    private static Site SiteOf(int cellX, int cellZ) =>
        Sites.GetOrAdd((cellX, cellZ, WorldGenerationConfig.Seed, WorldSeed.Profile), BuildFor);

    private static Site Build((int X, int Z, int Seed, WorldGenProfile Profile) key)
    {
        if (key.Profile != WorldGenProfile.Dynamic) return default;
        var h = SplitMix64.Hash(key.X, key.Z, key.Seed ^ (int)SiteSalt);
        if (SplitMix64.Unit(h, 0) >= WorldGenerationConfig.JungleShaftChance) return default;

        var span = Cell - 2 * Margin;
        var x = key.X * Cell + Margin + (int)(SplitMix64.Unit(h, 1) * span);
        var z = key.Z * Cell + Margin + (int)(SplitMix64.Unit(h, 2) * span);
        var column = ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift);
        var i = VoxelCoords.ColumnIndex(x & Chunk.SizeMask, z & Chunk.SizeMask);
        var top = column.Heights[i];
        if (column.Biomes[i] != Biome.Jungle || top < WorldGenerationConfig.JungleShaftMinGround
            || TerrainGenerator.IsWaterColumn(x, z, top)
            || FeatureExclusion.IntersectsDisc(x, z, Margin))
            return default;

        var depth = WorldGenerationConfig.JungleShaftMinDepth + (int)(SplitMix64.Unit(h, 3)
            * (WorldGenerationConfig.JungleShaftMaxDepth - WorldGenerationConfig.JungleShaftMinDepth + 1));
        var radius = MathUtils.Lerp(WorldGenerationConfig.JungleShaftMinRadius, WorldGenerationConfig.JungleShaftMaxRadius,
            SplitMix64.Unit(h, 4));
        float Drift(int index) => (SplitMix64.Unit(h, index) * 2f - 1f) * WorldGenerationConfig.JungleShaftDrift;
        return new Site(true, x, z, top, top - depth, radius, Drift(5), Drift(6), SplitMix64.Unit(h, 7) * MathF.Tau);
    }

    /// <summary>Whether (x, y, z) lies in the site's round hole, at or above its foot (its top is the caller's).</summary>
    private static bool InBody(in Site s, int x, int y, int z)
    {
        if (y < s.BottomY) return false;
        var t = Math.Clamp((s.TopY - y) / (float)(s.TopY - s.BottomY), 0f, 1f);
        var dx = x + 0.5f - (s.X + 0.5f + s.DriftX * t);
        var dz = z + 0.5f - (s.Z + 0.5f + s.DriftZ * t);
        var r = s.Radius + WorldGenerationConfig.JungleShaftWobble * MathF.Sin(s.Phase + y * 0.37f);
        if (y < s.BottomY + Bell) r += 2f * (s.BottomY + Bell - y) / Bell;
        return dx * dx + dz * dz < r * r;
    }

    /// <summary>
    /// What the shafts make of world cell (x, y, z) in a column whose top is <paramref name="top"/>: the mouth's
    /// cap or an opening on the column's top cell, a vine or air under it inside the hole, and nothing outside a
    /// hole or above the column's top.
    /// </summary>
    internal static Kind CellAt(int x, int y, int z, int top)
    {
        // Never deeper than the deepest shaft under the column's own top, which is what bounds WriteBand
        if (y > top || y < top - WorldGenerationConfig.JungleShaftMaxDepth
            || WorldSeed.Profile != WorldGenProfile.Dynamic) return Kind.None;
        var s = SiteOf(CellOf(x), CellOf(z));
        if (!s.Exists || !InBody(s, x, y, z)) return Kind.None;

        var covered = CoverRoll(x, z) < WorldGenerationConfig.JungleShaftCoverShare;
        if (y == top) return covered ? Kind.Cover : Kind.Air;
        if (!covered) return Kind.Air;

        // A vine hangs from the cap down an unbroken run of the hole
        var h = SplitMix64.Hash(x, z, WorldGenerationConfig.Seed ^ (int)VineSalt);
        if (SplitMix64.Unit(h, 0) >= WorldGenerationConfig.JungleShaftVineChance) return Kind.Air;
        var length = 1 + (int)(SplitMix64.Unit(h, 1) * WorldGenerationConfig.JungleShaftVineMaxLength);
        if (y < top - length) return Kind.Air;
        for (var above = y + 1; above < top; above++)
            if (!InBody(s, x, above, z)) return Kind.Air;
        return Kind.Vine;
    }

    /// <summary>The shaft of cell (<paramref name="cellX"/>, <paramref name="cellZ"/>), if it has one: its mouth's center
    /// column, the top it was sited on and its foot.</summary>
    internal static bool TryGetSite(int cellX, int cellZ, out int x, out int z, out int top, out int bottom)
    {
        var s = SiteOf(cellX, cellZ);
        (x, z, top, bottom) = (s.X, s.Z, s.TopY, s.BottomY);
        return s.Exists;
    }

    private static float CoverRoll(int x, int z) =>
        SplitMix64.Unit(SplitMix64.Hash(x, z, WorldGenerationConfig.Seed ^ (int)CoverSalt), 0);

    /// <summary>Whether a shaft's mouth comes within <paramref name="radius"/> blocks of column (x, z): a tree
    /// keeps its trunk off one. False outside Dynamic.</summary>
    internal static bool IntersectsDisc(int x, int z, int radius)
    {
        if (WorldSeed.Profile != WorldGenProfile.Dynamic) return false;
        for (var cx = CellOf(x - radius); cx <= CellOf(x + radius); cx++)
        for (var cz = CellOf(z - radius); cz <= CellOf(z + radius); cz++)
        {
            var s = SiteOf(cx, cz);
            if (!s.Exists) continue;
            var reach = radius + s.Radius + WorldGenerationConfig.JungleShaftWobble + WorldGenerationConfig.JungleShaftDrift;
            float dx = x - s.X, dz = z - s.Z;
            if (dx * dx + dz * dz < reach * reach) return true;
        }
        return false;
    }

    /// <summary>
    /// Writes every shaft cell of the chunk at world origin (worldX0, worldY0, worldZ0): air through the rock and
    /// soil, the cap's persistent leaves (their state into <paramref name="state"/>) and the vines. Runs right after
    /// the carvers, so the cave palette dresses the hole's walls like any cave face.
    /// </summary>
    internal static void Stamp(ushort[] blocks, ref byte[]? state, ColumnData column, int worldX0, int worldY0,
        int worldZ0)
    {
        if (WorldSeed.Profile != WorldGenProfile.Dynamic) return;
        var site = SiteOf(CellOf(worldX0), CellOf(worldZ0));
        // A chunk never spans two cells (the cell is a multiple of the chunk), so one site decides it
        if (!site.Exists || worldY0 > column.MaxHeight || worldY0 + Chunk.SizeMask < site.BottomY)
            return;

        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var top = column.Heights[VoxelCoords.ColumnIndex(x, z)];
            for (var y = 0; y < Chunk.Size; y++)
            {
                var kind = CellAt(worldX0 + x, worldY0 + y, worldZ0 + z, top);
                if (kind == Kind.None) continue;
                var idx = Chunk.Idx(x, y, z);
                blocks[idx] = kind switch
                {
                    Kind.Cover => CoverBlock,
                    Kind.Vine => VineBlock,
                    _ => BlockType.Air,
                };
                if (kind == Kind.Cover)
                {
                    state ??= new byte[Chunk.BlockCount];
                    state[idx] = CoverState;
                }
                else if (state != null)
                    state[idx] = 0;
            }
        }
    }

    /// <summary>Every world y the stamp can write over <paramref name="column"/>: no deeper than
    /// <see cref="WorldGenerationConfig.JungleShaftMaxDepth"/> under its lowest top, no higher than its tallest
    /// (<see cref="CellAt"/>'s own bounds).</summary>
    internal static StampBand WriteBand(ColumnData column) =>
        new(column.MinHeight - WorldGenerationConfig.JungleShaftMaxDepth, column.MaxHeight);
}
