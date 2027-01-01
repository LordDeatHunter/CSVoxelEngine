using System;
using VoxelEngine.WorldGen.Ocean;
using VoxelEngine.WorldGen.Shapes;

namespace VoxelEngine.WorldGen.Features;

/// <summary>
/// Oases: a rare green mini-biome deep in the desert. Decided per 2^<see cref="WorldFeatureConfig.OasisCellShift"/>-block
/// cell from a pure hash of (cell, seed), gated to the deep desert where <see cref="TerrainGenerator.SurfaceWaterGate"/>
/// keeps ordinary lakes out, and cached per cell (<see cref="SiteOf"/>). Seen from its center an oasis is a set of rings
/// measured by the column's <see cref="Edge"/>, its radial distance past the pond's rim:
/// <list type="bullet">
/// <item>the <b>pond</b> (edge below 0): an irregular lake whose rim is a <see cref="LobedOutline"/> of
/// <see cref="WorldFeatureConfig.OasisPondRadius"/> pushed in or out a little per column, holding water at the site's one
/// <see cref="Site.Surface"/>, shallow at the rim and deeper inward;</item>
/// <item>the sandy <b>bank</b> (<see cref="Site.BankWidth"/>, wide on one side of the pond and narrow on the other);</item>
/// <item>the <b>green ring</b> (<see cref="Site.GreenWidth"/>, lobed too), where the ground is grass and the palms and
/// flora grow densest;</item>
/// <item>the <b>fade</b> (<see cref="WorldFeatureConfig.OasisFadeWidth"/>), where the grass breaks into patches and the
/// flora thins back into the open desert.</item>
/// </list>
/// <see cref="Lushness"/> is the smooth 0..1 measure of all that (1 from the water out through the green ring, 0 past
/// the fade); the land is levelled to a basin one block over the water near the pond and blended back to the natural
/// ground through the fade (<see cref="ShapeColumn"/>, read by <see cref="TerrainGenerator.Compute"/>), so the pond is
/// always held by its own banks. The grass columns are marked in <see cref="ColumnData.Oasis"/>, the palms are planted by
/// <see cref="PalmShare"/>, the flora by <c>OasisFlora</c>, and the tint climate leans wet by the lushness, so the grass
/// and fronds read green. <see cref="IsOasis"/> is the mini-biome's tag (the camel's spawn rule can read it).
/// </summary>
public static class OasisGenerator
{
    private const int Salt = 0x0A51;
    // The column jitter salts: the pond's rim, and the grass edge's coarse patches and fine grain
    private const int RimSalt = 0x0A52;
    private const int PatchSalt = 0x0A53;
    private const int GrainSalt = 0x0A54;

    /// <summary>
    /// One oasis: its center column, the pond's water surface, and the outlines of its pond and green ring. A pure
    /// value of its cell and the seed.
    /// </summary>
    public sealed class Site
    {
        /// <summary>The center column.</summary>
        public int X { get; }

        /// <summary>The center column.</summary>
        public int Z { get; }

        /// <summary>The y of the pond's top water cell; the bank stands one above it.</summary>
        public int Surface { get; }

        private readonly LobedOutline _pond;
        private readonly LobedOutline _green;
        private readonly float _bankPhase;

        internal Site(int x, int z, int surface, ulong hash)
        {
            X = x;
            Z = z;
            Surface = surface;
            _pond = new LobedOutline(hash, 3, WorldFeatureConfig.OasisPondLobing);
            _green = new LobedOutline(hash, 9, WorldFeatureConfig.OasisGreenLobing);
            _bankPhase = SplitMix64.Unit(hash, 15) * MathF.Tau;
        }

        /// <summary>The pond's rim radius toward the column (x, z): its lobed outline plus the column's jitter.</summary>
        public float RimRadius(int x, int z) =>
            SmoothRimRadius(x, z) + 2f * WorldFeatureConfig.OasisPondRimJitter * LobedOutline.Jitter(x, z, RimSalt);

        /// <summary>The pond's lobed outline toward the column, without the column's jitter.</summary>
        public float SmoothRimRadius(int x, int z) => WorldFeatureConfig.OasisPondRadius * _pond.Factor(x - X, z - Z);

        /// <summary>The sandy bank's width toward the column: wide on one side of the pond, narrow on the other.</summary>
        public float BankWidth(int x, int z) =>
            WorldFeatureConfig.OasisBankMin + WorldFeatureConfig.OasisBankSpan
            * (0.5f + 0.5f * MathF.Cos(MathF.Atan2(z - Z, x - X) + _bankPhase));

        /// <summary>The green ring's width toward the column, lobed.</summary>
        public float GreenWidth(int x, int z) => WorldFeatureConfig.OasisGreenWidth * _green.Factor(x - X, z - Z);
    }

    private static readonly GenerationalCache<(int X, int Z), Site?> Cache =
        new(WorldGenerationConfig.CellCacheCapacity, WorldGenerationConfig.CellCacheGenerations);

    private static readonly Func<(int X, int Z), Site?> BuildFor = static key => Build(key.X, key.Z);

    /// <summary>Drops every cached site (<see cref="WorldSeed.Apply"/>): they depend on the seed.</summary>
    internal static void ResetCache() => Cache.Clear();

    /// <summary>The oasis cell (cellX, cellZ) holds, or null. A pure function of the cell and the seed.</summary>
    public static Site? SiteOf(int cellX, int cellZ) =>
        WorldFeatureConfig.OasesEnabled ? Cache.GetOrAdd((cellX, cellZ), BuildFor) : null;

    /// <summary>
    /// The oasis a cell holds: its center column and the pond's surface, or false. A pure function of the cell and
    /// the seed.
    /// </summary>
    public static bool TryGetCenter(int cellX, int cellZ, out int centerX, out int centerZ, out int surface)
    {
        var site = SiteOf(cellX, cellZ);
        centerX = site?.X ?? 0;
        centerZ = site?.Z ?? 0;
        surface = site?.Surface ?? 0;
        return site != null;
    }

    private static Site? Build(int cellX, int cellZ)
    {
        if (!TryRollCenter(cellX, cellZ, out var centerX, out var centerZ, out var hash)) return null;
        var radius = WorldFeatureConfig.OasisRadius;
        if (FeatureExclusion.IntersectsDisc(centerX, centerZ, radius)
            || VoxelEngine.WorldGen.Volcanoes.VolcanoSites.IntersectsConeDisc(centerX, centerZ, radius))
            return null;
        // Two footprints never overlap: of two raw rolls closer than both radii, the one in the earlier cell wins
        if (EarlierRollNear(cellX, cellZ, centerX, centerZ)) return null;

        // The deep desert only: where SurfaceWaterGate keeps ordinary lakes out
        var biome = TerrainGenerator.BiomeWeights(centerX, centerZ, out _, out var desertWeight);
        if (biome != Biome.Desert || TerrainGenerator.SurfaceWaterGate(desertWeight) > 0f) return null;
        // Never on a desert coast (Dynamic; a Legacy world keeps its oases): the basin is levelled to the pond and kept
        // dry, so a footprint meeting the sea would stand as a dry bowl in it, its pond sunk to the low ground round it
        if (WorldSeed.Profile == WorldGenProfile.Dynamic && SeaReach.Meets(centerX, centerZ, radius + 1)) return null;

        // The water sits one under the lowest ground of the center and eight points round the pond, so the oasis
        // lies in its hollow rather than perched on a dune
        var low = TerrainGenerator.LandHeight(centerX, centerZ, out _, out _, out _, out _);
        const float ring = WorldFeatureConfig.OasisPondRadius;
        for (var k = 0; k < 8; k++)
        {
            var angle = k * (MathF.Tau / 8f);
            low = MathF.Min(low, TerrainGenerator.LandHeight(centerX + ring * MathF.Cos(angle),
                centerZ + ring * MathF.Sin(angle), out _, out _, out _, out _));
        }
        return new Site(centerX, centerZ, (int)low - 1, hash);
    }

    private static bool TryRollCenter(int cellX, int cellZ, out int centerX, out int centerZ, out ulong hash)
    {
        centerX = 0;
        centerZ = 0;
        hash = SplitMix64.Hash(cellX, cellZ, WorldGenerationConfig.Seed ^ Salt);
        var roll = (SplitMix64.Mix(hash) >> 40) * (1f / (1 << 24));
        if (roll >= WorldFeatureConfig.OasisChance) return false;

        var span = (ulong)(1 << WorldFeatureConfig.OasisCellShift);
        centerX = (cellX << WorldFeatureConfig.OasisCellShift) + (int)(SplitMix64.Mix(hash + 1) % span);
        centerZ = (cellZ << WorldFeatureConfig.OasisCellShift) + (int)(SplitMix64.Mix(hash + 2) % span);
        return true;
    }

    // Whether a neighbor cell before this one (row-major) rolled a center whose footprint would touch this one's
    private static bool EarlierRollNear(int cellX, int cellZ, int centerX, int centerZ)
    {
        var reach = 2 * WorldFeatureConfig.OasisRadius;
        for (var gx = cellX - 1; gx <= cellX + 1; gx++)
        for (var gz = cellZ - 1; gz <= cellZ + 1; gz++)
        {
            if (gx > cellX || (gx == cellX && gz >= cellZ)) continue;
            if (!TryRollCenter(gx, gz, out var cx, out var cz, out _)) continue;
            var dx = (long)cx - centerX;
            var dz = (long)cz - centerZ;
            if (dx * dx + dz * dz <= (long)reach * reach) return true;
        }
        return false;
    }

    /// <summary>Reserves space around any successful raw roll without querying land height.</summary>
    internal static bool IntersectsCandidateDisc(int x, int z, int radius)
    {
        var reach = radius + WorldFeatureConfig.OasisRadius;
        var shift = WorldFeatureConfig.OasisCellShift;
        for (var gx = (x - reach) >> shift; gx <= (x + reach) >> shift; gx++)
        for (var gz = (z - reach) >> shift; gz <= (z + reach) >> shift; gz++)
        {
            if (!TryRollCenter(gx, gz, out var cx, out var cz, out _)) continue;
            var dx = (long)cx - x;
            var dz = (long)cz - z;
            if (dx * dx + dz * dz <= (long)reach * reach) return true;
        }
        return false;
    }

    /// <summary>
    /// The oasis whose footprint holds the column (x, z): inside its bounding radius and short of the fade's end. A
    /// pure function of (x, z) and the seed.
    /// </summary>
    public static bool TryGetSite(int x, int z, out Site site)
    {
        site = null!;
        const int radius = WorldFeatureConfig.OasisRadius;
        const int shift = WorldFeatureConfig.OasisCellShift;
        for (var cellX = (x - radius) >> shift; cellX <= (x + radius) >> shift; cellX++)
        for (var cellZ = (z - radius) >> shift; cellZ <= (z + radius) >> shift; cellZ++)
        {
            if (SiteOf(cellX, cellZ) is not { } found) continue;
            var dx = x - found.X;
            var dz = z - found.Z;
            if (dx * dx + dz * dz > radius * radius) continue;
            if (SmoothEdge(found, x, z) >= FadeEnd(found, x, z)) continue;
            site = found;
            return true;
        }
        return false;
    }

    /// <summary>Whether any oasis's disc can meet the inclusive world box: a chunk column it is false for asks none of its
    /// columns.</summary>
    internal static bool Meets(int minX, int minZ, int maxX, int maxZ)
    {
        const int radius = WorldFeatureConfig.OasisRadius;
        const int shift = WorldFeatureConfig.OasisCellShift;
        for (var cellX = (minX - radius) >> shift; cellX <= (maxX + radius) >> shift; cellX++)
        for (var cellZ = (minZ - radius) >> shift; cellZ <= (maxZ + radius) >> shift; cellZ++)
            if (SiteOf(cellX, cellZ) is { } site && site.X >= minX - radius && site.X <= maxX + radius
                && site.Z >= minZ - radius && site.Z <= maxZ + radius) return true;
        return false;
    }

    /// <summary>
    /// The column's radial distance past the pond's rim, in blocks: below 0 in the pond, 0 at its rim, growing
    /// outward.
    /// </summary>
    public static float Edge(Site site, int x, int z)
    {
        var dx = x - site.X;
        var dz = z - site.Z;
        return MathF.Sqrt(dx * dx + dz * dz) - site.RimRadius(x, z);
    }

    /// <summary>
    /// <see cref="Edge"/> measured from the pond's smooth outline, without the rim's column jitter: what the rings past
    /// the bank (the green, the fade, the palms' thinning) are measured by, so they ease out evenly.
    /// </summary>
    public static float SmoothEdge(Site site, int x, int z)
    {
        var dx = x - site.X;
        var dz = z - site.Z;
        return MathF.Sqrt(dx * dx + dz * dz) - site.SmoothRimRadius(x, z);
    }

    // Where the green ring ends and where the fade ends, as edges
    private static float GreenEnd(Site site, int x, int z) => site.BankWidth(x, z) + site.GreenWidth(x, z);

    private static float FadeEnd(Site site, int x, int z) => GreenEnd(site, x, z) + WorldFeatureConfig.OasisFadeWidth;

    /// <summary>
    /// How lush the oasis is at the column, 0..1: 1 from the water out through the green ring, easing to 0 across
    /// the fade. Measured from the smooth outline (<see cref="SmoothEdge"/>), so the tint and the flora thin evenly.
    /// </summary>
    public static float Lushness(Site site, int x, int z)
    {
        var edge = SmoothEdge(site, x, z);
        var green = GreenEnd(site, x, z);
        return 1f - MathUtils.SmoothStep(green, green + WorldFeatureConfig.OasisFadeWidth, edge);
    }

    /// <summary>The <see cref="Lushness"/> of the oasis holding the column, 0 outside every oasis.</summary>
    public static float LushnessAt(int x, int z) => TryGetSite(x, z, out var site) ? Lushness(site, x, z) : 0f;

    /// <summary>
    /// The oasis mini-biome's tag: whether the column lies in an oasis's lush ground (its pond, bank and green ring
    /// and the greener half of the fade). What a spawn rule targeting oases (the camel's) reads; the stored biome
    /// stays the desert's.
    /// </summary>
    public static bool IsOasis(int x, int z) => LushnessAt(x, z) >= 0.5f;

    /// <summary>Whether the column (x, z) lies in an oasis footprint (out to the end of its fade).</summary>
    public static bool IsDisc(int x, int z) => TryGetSite(x, z, out _);

    /// <summary>
    /// Whether the column (x, z) is inside an oasis footprint, and that oasis's center and surface. A pure function
    /// of (x, z) and the seed.
    /// </summary>
    public static bool TryGetDisc(int x, int z, out int centerX, out int centerZ, out int surface)
    {
        var found = TryGetSite(x, z, out var site);
        centerX = found ? site.X : 0;
        centerZ = found ? site.Z : 0;
        surface = found ? site.Surface : 0;
        return found;
    }

    /// <summary>Whether the column (x, z) is in an oasis's pond.</summary>
    public static bool IsPond(int x, int z) => TryGetSite(x, z, out var site) && Edge(site, x, z) < 0f;

    /// <summary>Whether a land column of the site is on its sandy bank (past the rim, short of the green).</summary>
    public static bool IsBank(Site site, int x, int z)
    {
        var edge = Edge(site, x, z);
        return edge >= 0f && edge < site.BankWidth(x, z);
    }

    /// <summary>
    /// Whether a land column of the site wears grass: past the bank, where the lushness, broken into coarse patches
    /// and a fine grain through the fade, stays over one half.
    /// </summary>
    public static bool IsGrass(Site site, int x, int z)
    {
        var edge = Edge(site, x, z);
        if (edge < site.BankWidth(x, z)) return false;
        var patchy = Lushness(site, x, z)
                     + 0.6f * LobedOutline.Jitter(x >> 2, z >> 2, PatchSalt)
                     + 0.3f * LobedOutline.Jitter(x, z, GrainSalt);
        return patchy > 0.5f;
    }

    /// <summary>
    /// The share of the palm species' density a land column of an oasis takes: full from the water's edge through
    /// the first half of the green ring, thinning to none at its end, 0 in the pond and outside every oasis.
    /// </summary>
    public static float PalmShare(int x, int z)
    {
        if (!TryGetSite(x, z, out var site)) return 0f;
        if (Edge(site, x, z) < 0.5f) return 0f;
        var edge = SmoothEdge(site, x, z);
        var green = GreenEnd(site, x, z);
        return 1f - MathUtils.SmoothStep(0.5f * green, green, edge);
    }

    /// <summary>
    /// Shapes one column's land height for the oasis holding it: the pond's floor (one under the surface at the rim,
    /// deeper inward), or the basin's land (one over the water at the bank, rising gently outward, blended back to
    /// <paramref name="height"/> through the outer green and the fade). Returns <paramref name="height"/> unchanged
    /// outside every oasis.
    /// </summary>
    public static float ShapeColumn(Site site, int x, int z, float height, out bool pond)
    {
        var edge = Edge(site, x, z);
        pond = edge < 0f;
        if (pond)
        {
            var depth = Math.Clamp(1 + (int)(-edge / WorldFeatureConfig.OasisPondDeepening), 1,
                WorldFeatureConfig.OasisMaxDepth);
            return site.Surface - depth;
        }

        var bank = site.BankWidth(x, z);
        var target = site.Surface + 1 + MathF.Max(0f, edge - bank) * WorldFeatureConfig.OasisBankRise;
        var flat = bank + WorldFeatureConfig.OasisFlatShare * site.GreenWidth(x, z);
        var weight = 1f - MathUtils.SmoothStep(flat, FadeEnd(site, x, z), SmoothEdge(site, x, z));
        return MathUtils.Lerp(height, target, weight);
    }
}
