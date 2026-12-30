using System;
using VoxelEngine.WorldGen.Anomalies;
using VoxelEngine.WorldGen.Arches;
using VoxelEngine.WorldGen.Monoliths;
using VoxelEngine.WorldGen.Prows;
using VoxelEngine.WorldGen.Shapes;
using VoxelEngine.WorldGen.Spires;
using VoxelEngine.WorldGen.Structures;
using VoxelEngine.WorldGen.Water;

namespace VoxelEngine.WorldGen.Features;

/// <summary>
/// Where the bamboo groves lie: a small mini-biome inside the jungle and the warm wet forest at its edge, at most
/// one per <see cref="BambooConfig.CellBlocks"/> cell, on fairly gentle ground no structure or landmark stands on.
/// A grove is a <see cref="LobedOutline"/> of dense culms (<see cref="BambooStamp"/>) cut by two crossing families of
/// winding paths and a glade in its middle. The stored biome stays the host's; <see cref="IsGrove"/> is the
/// mini-biome's tag, which the panda's spawn rule and the shown biome name read. Pure functions of position and seed,
/// Dynamic worlds only, any thread. The site test never asks for a tree or a chunk column, since the trees
/// (<see cref="TreeGenerator"/>) ask it.
/// </summary>
public static class BambooGroves
{
    private const int Salt = 0x0BA4B0;
    private const int FraySalt = 0x0BA4B1;

    /// <summary>One grove. A pure value of its cell and the seed.</summary>
    public sealed class Site
    {
        /// <summary>The center column.</summary>
        public int X { get; }

        /// <summary>The center column.</summary>
        public int Z { get; }

        /// <summary>The outline's nominal radius.</summary>
        public float Radius { get; }

        private readonly LobedOutline _outline;
        private readonly float _cos, _sin, _crossCos, _crossSin;
        private readonly float _phase;

        internal Site(int x, int z, float radius, ulong hash)
        {
            X = x;
            Z = z;
            Radius = radius;
            _outline = new LobedOutline(hash, 4, BambooConfig.Lobing);
            var heading = SplitMix64.Unit(hash, 10) * MathF.Tau;
            // The second family crosses the first at 60 to 90 degrees, so the ways never run together
            var cross = heading + MathF.PI * (1f / 3f + SplitMix64.Unit(hash, 11) / 6f);
            (_sin, _cos) = MathF.SinCos(heading);
            (_crossSin, _crossCos) = MathF.SinCos(cross);
            _phase = SplitMix64.Unit(hash, 12) * MathF.Tau;
        }

        /// <summary>How many blocks inside the outline the column lies, negative outside it.</summary>
        internal float Inside(int x, int z)
        {
            float dx = x - X, dz = z - Z;
            return Radius * _outline.Factor(dx, dz) - MathF.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>Whether the column lies on one of the grove's ways through or in its glade.</summary>
        internal bool IsOpen(int x, int z)
        {
            float dx = x - X, dz = z - Z;
            return dx * dx + dz * dz < BambooConfig.GladeRadius * BambooConfig.GladeRadius
                   || OnLine(dx * _cos + dz * _sin, dz * _cos - dx * _sin, _phase)
                   || OnLine(dx * _crossCos + dz * _crossSin, dz * _crossCos - dx * _crossSin, _phase + 2f);
        }

        /// <summary>0..1 how thick the culms stand round the column: slow waves across the grove.</summary>
        internal float Patch(int x, int z)
        {
            const float scale = MathF.Tau / (2f * BambooConfig.PatchBlocks);
            return 0.5f + 0.25f * (MathF.Sin(x * scale + _phase) + MathF.Sin(z * scale * 1.3f + x * scale * 0.4f + _phase));
        }

        // Whether a column "across" from the family's middle line and "along" it is on one of the swaying lines
        private static bool OnLine(float across, float along, float phase)
        {
            across += BambooConfig.PathSway * MathF.Sin(along * (MathF.Tau / (2f * BambooConfig.PathSwayBlocks)) + phase);
            var line = MathF.Round(across / BambooConfig.PathSpacing) * BambooConfig.PathSpacing;
            return MathF.Abs(across - line) <= BambooConfig.PathHalfWidth;
        }
    }

    // How far past its center a grove's outline can reach
    private const float Reach = BambooConfig.MaxRadius * (1f + BambooConfig.Lobing);

    private static readonly GenerationalCache<(int X, int Z), Site?> Cache =
        new(BambooConfig.CacheCapacity, BambooConfig.CacheGenerations);

    private static readonly Func<(int X, int Z), Site?> BuildFor = static key => Build(key.X, key.Z);

    /// <summary>Drops every cached site (<see cref="WorldSeed.Apply"/>): they depend on the seed.</summary>
    internal static void ResetCache() => Cache.Clear();

    private static bool Active => BambooConfig.Enabled && WorldSeed.Profile == WorldGenProfile.Dynamic;

    /// <summary>The grove of cell (<paramref name="cellX"/>, <paramref name="cellZ"/>), or null.</summary>
    public static Site? SiteOf(int cellX, int cellZ) => Active ? Cache.GetOrAdd((cellX, cellZ), BuildFor) : null;

    /// <summary>The grove whose outline reaches into the inclusive box of columns, or null: groves stand far enough
    /// apart that no chunk column meets two.</summary>
    internal static Site? Meeting(int minX, int minZ, int maxX, int maxZ)
    {
        if (!Active) return null;
        TerrainSites.CellRange(minX, BambooConfig.CellBlocks, Reach, out var fromX, out _);
        TerrainSites.CellRange(maxX, BambooConfig.CellBlocks, Reach, out _, out var toX);
        TerrainSites.CellRange(minZ, BambooConfig.CellBlocks, Reach, out var fromZ, out _);
        TerrainSites.CellRange(maxZ, BambooConfig.CellBlocks, Reach, out _, out var toZ);
        for (var cellX = fromX; cellX <= toX; cellX++)
        for (var cellZ = fromZ; cellZ <= toZ; cellZ++)
        {
            if (SiteOf(cellX, cellZ) is not { } site) continue;
            var reach = site.Radius * (1f + BambooConfig.Lobing);
            if (site.X + reach >= minX && site.X - reach <= maxX && site.Z + reach >= minZ && site.Z - reach <= maxZ)
                return site;
        }
        return null;
    }

    /// <summary>Whether the column lies in a bamboo forest: far enough inside a grove's outline that its bamboo, and not
    /// the trees around it, is what stands there.</summary>
    public static bool IsGrove(int x, int z) =>
        Meeting(x, z, x, z) is { } site && site.Inside(x, z) >= BambooConfig.TreeLine;

    /// <summary>The grove whose box comes within <paramref name="range"/> blocks of the column, or null.</summary>
    public static Site? Near(int x, int z, int range) => Meeting(x - range, z - range, x + range, z + range);

    /// <summary>Whether the site's floor litter covers the column, fraying into the host's ground at the edge.</summary>
    internal static bool HasLitter(Site site, int x, int z) =>
        site.Inside(x, z) + BambooConfig.LitterFray * LobedOutline.Jitter(x, z, FraySalt) > BambooConfig.TreeLine;

    private static Site? Build(int cellX, int cellZ)
    {
        var hash = SplitMix64.Hash(cellX, cellZ, WorldGenerationConfig.Seed ^ Salt);
        // The cell's one chance roll, so trying more spots never makes groves more common than their chance
        if (SplitMix64.Unit(hash, 0) >= BambooConfig.Chance) return null;
        const int span = BambooConfig.CellBlocks - 2 * BambooConfig.CellMargin;
        for (var attempt = 0; attempt < BambooConfig.SiteAttempts; attempt++)
        {
            var roll = SplitMix64.Mix(hash + (ulong)attempt * 31UL);
            var x = cellX * BambooConfig.CellBlocks + BambooConfig.CellMargin + (int)(SplitMix64.Unit(roll, 1) * span);
            var z = cellZ * BambooConfig.CellBlocks + BambooConfig.CellMargin + (int)(SplitMix64.Unit(roll, 2) * span);
            var radius = MathUtils.Lerp(BambooConfig.MinRadius, BambooConfig.MaxRadius, SplitMix64.Unit(roll, 3));
            if (Fits(x, z, radius)) return new Site(x, z, radius, roll);
        }
        return null;
    }

    // The cheapest and most telling question first: nearly every spot of the world falls to its climate
    private static bool Fits(int x, int z, float radius)
    {
        BiomeClassifier.BiomeWeights(x, z, out _, out _, out _, out var jungle);
        if (jungle < BambooConfig.MinJungleWeight) return false;
        var reach = (int)MathF.Ceiling(radius * (1f + BambooConfig.Lobing));
        var clear = (long)reach + BambooConfig.SpawnClearance;
        return (long)x * x + (long)z * z >= clear * clear && IsHostGround(x, z, radius) && !IsCrowded(x, z, reach);
    }

    // Fairly gentle land of the jungle or its forest, above the shore and below the bare rock. A river may cut through a
    // grove, but its middle and most of its rim are dry
    private static bool IsHostGround(int x, int z, float radius)
    {
        TerrainSites.RimRange(x, z, radius, TerrainGenerator.LandHeightAt, out var low, out var high);
        if (high - low > BambooConfig.MaxRelief || high >= TerrainGenerator.MountainRockHeight
            || !SurfaceClearance.Allows((int)high + 1, BambooConfig.MaxHeight) || !IsHostColumn(x, z))
            return false;
        var refused = 0;
        for (var k = 0; k < TerrainSites.RimPoints; k++)
        {
            TerrainSites.RimPoint(x, z, radius * 0.7f, k, out var rimX, out var rimZ);
            if (!IsHostColumn(rimX, rimZ) && ++refused > BambooConfig.MaxRefusedRimPoints) return false;
        }
        return true;
    }

    private static bool IsHostColumn(float x, float z)
    {
        var ground = (int)TerrainGenerator.LandHeightAt(x, z);
        return TerrainGenerator.BiomeAt(x, z) is Biome.Jungle or Biome.Forest && !TerrainGenerator.IsBeachHeight(ground)
               && !TerrainGenerator.IsWaterColumn((int)MathF.Floor(x), (int)MathF.Floor(z), ground);
    }

    // Whether anything that is built on, carves or reshapes the ground reaches into the box
    private static bool IsCrowded(int x, int z, int reach)
    {
        var (minX, minZ, maxX, maxZ) = (x - reach, z - reach, x + reach, z + reach);
        return FeatureExclusion.IntersectsDisc(x, z, reach)
               || SurfaceStructureFootprints.Meets(minX, minZ, maxX, maxZ)
               || WaterfallSites.Meets(minX, minZ, maxX, maxZ) || SpireFalls.Meets(minX, minZ, maxX, maxZ)
               || SpireSites.Meets(minX, minZ, maxX, maxZ) || MegaArchSites.Meets(minX, minZ, maxX, maxZ)
               || AnomalySites.Meets(minX, minZ, maxX, maxZ) || MonolithSites.Meets(minX, minZ, maxX, maxZ)
               || CliffProwSites.Meets(minX, minZ, maxX, maxZ);
    }
}
