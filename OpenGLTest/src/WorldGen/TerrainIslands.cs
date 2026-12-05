using System;
using System.Numerics;

namespace VoxelEngine.WorldGen;

/// <summary>
/// The ocean-gated island term of BIOMEGEN §6: a 0..1 island land weight that
/// <see cref="BiomeClassifier.BiomeWeights(float, float, out float, out float, out float)"/> folds into the
/// ocean weight as oceanWeight * (1 - island). Two noise channels rise out of deep water, a large one
/// (<see cref="TerrainNoise.IslandNoise"/>) and a small one (<see cref="TerrainNoise.IslandSmallNoise"/>), and a
/// stateless hashed archipelago footprint (one elongated ellipse per
/// <see cref="WorldGenerationConfig.ArchipelagoCellBlocks"/> cell) lowers the small channel's threshold and raises
/// its gain, so islets string out into chains. A pure function of (x, z) and the seed, thread-safe, and it reads
/// no height, so no site factory that reads the ocean weight can recurse through it. Exactly 0 wherever the
/// pre-island ocean weight is at or below <see cref="WorldGenerationConfig.OceanShoreWeight"/> or
/// <see cref="TerrainRelief.SpawnClear"/> is 0, so land, the coast band and the spawn keep their bits.
/// </summary>
internal static class TerrainIslands
{
    private const int ArchipelagoSalt = 0x41524348; // "ARCH"

    /// <summary>
    /// The archipelago candidate of cell (<paramref name="gx"/>, <paramref name="gz"/>): false when the cell's
    /// roll misses (every out zeroed), else an ellipse centered inside the cell with its half length along the
    /// unit <paramref name="direction"/> and its half width across it.
    /// </summary>
    internal static bool TryGetArchipelago(int gx, int gz, out float centerX, out float centerZ, out float halfLength,
        out float halfWidth, out Vector2 direction)
    {
        if (!TerrainSites.TryRoll(gx, gz, WorldGenerationConfig.ArchipelagoCellBlocks, ArchipelagoSalt,
                WorldGenerationConfig.ArchipelagoChance, WorldGenerationConfig.ArchipelagoSizeSkew,
                out var hash, out centerX, out centerZ, out var size))
        {
            halfLength = 0f;
            halfWidth = 0f;
            direction = Vector2.Zero;
            return false;
        }

        halfLength = MathUtils.Lerp(WorldGenerationConfig.ArchipelagoMinHalfLength,
            WorldGenerationConfig.ArchipelagoMaxHalfLength, size);
        var angle = SplitMix64.Unit(hash, 4) * MathF.Tau;
        direction = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
        halfWidth = halfLength * MathUtils.Lerp(WorldGenerationConfig.ArchipelagoMinAspect,
            WorldGenerationConfig.ArchipelagoMaxAspect, SplitMix64.Unit(hash, 5));
        return true;
    }

    /// <summary>
    /// 0..1 how deep (x, z) lies in the archipelago footprint of cell (<paramref name="gx"/>,
    /// <paramref name="gz"/>): 1 inside the core share of the ellipse, easing to 0 at its rim, 0 outside it or
    /// when the cell rolls no archipelago.
    /// </summary>
    internal static float FootprintWeight(int gx, int gz, float x, float z)
    {
        if (!TryGetFootprint(gx, gz, x, z, 0f, out var u, out var v, out _, out _)) return 0f;
        var e = MathF.Sqrt(u * u + v * v);
        if (e >= 1f) return 0f;

        return 1f - MathUtils.SmoothStep(WorldGenerationConfig.ArchipelagoCoreShare, 1f, e);
    }

    /// <summary>
    /// Where (x, z) lies against the archipelago ellipse of cell (<paramref name="gx"/>, <paramref name="gz"/>):
    /// false when the cell rolls no archipelago or the point is <paramref name="beyond"/> blocks or more past
    /// the ellipse's half length from its center (the cull), else its coordinates along (<paramref name="u"/>)
    /// and across (<paramref name="v"/>) the chain in units of the half length and half width (the rim is
    /// u² + v² = 1) and those two half axes.
    /// </summary>
    internal static bool TryGetFootprint(int gx, int gz, float x, float z, float beyond, out float u, out float v,
        out float halfLength, out float halfWidth)
    {
        u = 0f;
        v = 0f;
        if (!TryGetArchipelago(gx, gz, out var centerX, out var centerZ, out halfLength, out halfWidth,
                out var direction))
            return false;

        var dx = x - centerX;
        var dz = z - centerZ;
        var d2 = dx * dx + dz * dz;
        var reach = halfLength + beyond;
        if (d2 >= reach * reach) return false;

        var along = dx * direction.X + dz * direction.Y;
        var across = -dx * direction.Y + dz * direction.X;
        u = along / halfLength;
        v = across / halfWidth;
        return true;
    }

    /// <summary>0..1 the strongest archipelago footprint over (x, z): the max of
    /// <see cref="FootprintWeight"/> over every cell that can reach it, so overlapping footprints combine by
    /// max.</summary>
    internal static float ArchipelagoWeight(float x, float z)
    {
        // A multiplier, not an early return: the flag is a compile-time const.
        var enabled = WorldGenerationConfig.ArchipelagosEnabled ? 1f : 0f;
        var cellBlocks = WorldGenerationConfig.ArchipelagoCellBlocks;
        TerrainSites.CellRange(x, cellBlocks, WorldGenerationConfig.ArchipelagoMaxHalfLength, out var minX,
            out var maxX);
        TerrainSites.CellRange(z, cellBlocks, WorldGenerationConfig.ArchipelagoMaxHalfLength, out var minZ,
            out var maxZ);
        var best = 0f;
        for (var gx = minX; gx <= maxX; gx++)
        for (var gz = minZ; gz <= maxZ; gz++)
        {
            var w = FootprintWeight(gx, gz, x, z);
            if (w > best) best = w;
        }

        return best * enabled;
    }

    /// <summary>
    /// 0..1 how much island land rises at (x, z) out of an ocean of pre-island weight
    /// <paramref name="oceanWeight"/>. Exactly 0 at or below <see cref="WorldGenerationConfig.OceanShoreWeight"/>
    /// and wherever <see cref="TerrainRelief.SpawnClear"/> is 0, both checked before any noise read or hash, so
    /// land pays one compare. Nondecreasing in <paramref name="oceanWeight"/>.
    /// </summary>
    internal static float LandWeight(float x, float z, float oceanWeight)
    {
        if (oceanWeight <= WorldGenerationConfig.OceanShoreWeight) return 0f;
        return LandWeight(x, z, oceanWeight, BiomeClassifier.ContinentAt(x, z), out _);
    }

    /// <summary>
    /// <see cref="LandWeight(float, float, float)"/> for a column whose continent sample
    /// (<see cref="BiomeClassifier.ContinentAt"/>) is already read, plus the Dynamic rise budget
    /// <paramref name="rise"/>: how many blocks above <see cref="WorldGenerationConfig.SeaLevel"/> the island
    /// may stand there (<see cref="IslandProfile"/>). Both are 0 wherever the weight is.
    /// </summary>
    internal static float LandWeight(float x, float z, float oceanWeight, float continent, out float rise)
    {
        rise = 0f;
        if (oceanWeight <= WorldGenerationConfig.OceanShoreWeight) return 0f;
        var clear = TerrainRelief.SpawnClear(x, z);
        if (clear <= 0f) return 0f;
        return Land(x, z, oceanWeight, clear, ArchipelagoWeight(x, z), Offshore(continent), out rise);
    }

    /// <summary>
    /// <see cref="LandWeight(float, float, float, float, out float)"/> with a given 0..1 archipelago weight in
    /// place of <see cref="ArchipelagoWeight"/> and a given 0..1 offshore fade in place of <see cref="Offshore"/>:
    /// the same guards, a seam for the tests. The weight and the budget are nondecreasing in both.
    /// </summary>
    internal static float LandWeight(float x, float z, float oceanWeight, float archipelago, float offshore,
        out float rise)
    {
        rise = 0f;
        if (oceanWeight <= WorldGenerationConfig.OceanShoreWeight) return 0f;
        var clear = TerrainRelief.SpawnClear(x, z);
        if (clear <= 0f) return 0f;
        return Land(x, z, oceanWeight, clear, archipelago, offshore, out rise);
    }

    /// <summary>
    /// 0..1 how far past the full-ocean line a column of continent sample <paramref name="continent"/> lies: 0
    /// at <see cref="WorldGenerationConfig.ContinentOceanStart"/> (and on the coast side of it), 1 from
    /// <see cref="WorldGenerationConfig.IslandOffshoreSpan"/> further out. A smooth stand-in for the distance
    /// from the shore: a Dynamic island just off a coast is thinned and kept low.
    /// </summary>
    internal static float Offshore(float continent) =>
        MathUtils.SmoothStep(WorldGenerationConfig.ContinentOceanStart,
            WorldGenerationConfig.ContinentOceanStart - WorldGenerationConfig.IslandOffshoreSpan, continent);

    /// <summary>
    /// The land target of a Dynamic island column: the land profile <paramref name="land"/> split into the
    /// mainland share of its land weight, (1 - <paramref name="preOceanWeight"/>), which keeps the profile,
    /// and the island share, <paramref name="preOceanWeight"/> * <paramref name="island"/>, which takes
    /// <see cref="WorldGenerationConfig.SeaLevel"/> plus the profile's rise soft-capped at
    /// <paramref name="rise"/>. So an island never takes the raw inland relief (highlands and ranges run on
    /// under the sea) and stands at most its budget above the sea; at an island weight of 0 the caller skips
    /// it and the column keeps its bits.
    /// </summary>
    internal static float IslandProfile(float land, float preOceanWeight, float island, float rise)
    {
        var mainland = 1f - preOceanWeight;
        var share = preOceanWeight * island;
        return (mainland * land + share * IslandLand(land, rise)) / (mainland + share);
    }

    /// <summary><see cref="WorldGenerationConfig.SeaLevel"/> plus the rise of <paramref name="land"/> above
    /// it eased toward <paramref name="rise"/> (low hills keep most of their height, a range under the sea
    /// tops out at the budget); land at or below the sea is kept.</summary>
    private static float IslandLand(float land, float rise)
    {
        var above = land - WorldGenerationConfig.SeaLevel;
        if (above <= 0f) return land;
        if (rise <= 0f) return WorldGenerationConfig.SeaLevel;
        return WorldGenerationConfig.SeaLevel + rise * (1f - MathF.Exp(-above / rise));
    }

    /// <summary>The island weight past the guards: the stronger of the two channels, scaled by how far past
    /// the shore band the ocean lies and by the spawn clearing, each channel's noise ramp raised in Dynamic by
    /// up to <see cref="WorldGenerationConfig.IslandShoreThresholdLift"/> at the full-ocean line, easing to none
    /// <see cref="WorldGenerationConfig.IslandOffshoreSpan"/> further out (Legacy keeps its bits), so a weak island
    /// off a coast stays under water while a strong core still saturates; and its rise budget, the stronger
    /// channel's budget ramped over its noise from its land threshold to the noise top, under the same scale and
    /// eased from <see cref="WorldGenerationConfig.IslandShoreRiseShare"/> of it the same way.</summary>
    private static float Land(float x, float z, float oceanWeight, float clear, float archipelago, float offshore,
        out float rise)
    {
        var enabled = WorldGenerationConfig.IslandsEnabled ? 1f : 0f;
        var deep = MathUtils.SmoothStep(WorldGenerationConfig.OceanShoreWeight, 1f, oceanWeight);
        // Adding an exact 0 in Legacy keeps its thresholds' bits
        var lift = WorldSeed.Profile == WorldGenProfile.Dynamic
            ? WorldGenerationConfig.IslandShoreThresholdLift * (1f - offshore)
            : 0f;
        var largeNoise = TerrainNoise.IslandNoise.GetNoise(x, z);
        var large = MathUtils.SmoothStep(WorldGenerationConfig.IslandLargeStart + lift,
            WorldGenerationConfig.IslandLargeEnd + lift, largeNoise) * WorldGenerationConfig.IslandLargeGain;
        var drop = WorldGenerationConfig.ArchipelagoThresholdDrop * archipelago;
        var smallNoise = TerrainNoise.IslandSmallNoise.GetNoise(x, z);
        var small = MathUtils.SmoothStep(WorldGenerationConfig.IslandSmallStart - drop + lift,
                        WorldGenerationConfig.IslandSmallEnd - drop + lift, smallNoise)
                    * MathUtils.Lerp(WorldGenerationConfig.IslandSmallGain, WorldGenerationConfig.ArchipelagoSmallGain,
                        archipelago);
        var scale = deep * clear * enabled;
        rise = MathF.Max(
                   WorldGenerationConfig.IslandLargeRise
                   * MathUtils.SmoothStep(WorldGenerationConfig.IslandLargeStart, 1f, largeNoise),
                   MathUtils.Lerp(WorldGenerationConfig.IslandSmallRise, WorldGenerationConfig.ArchipelagoSmallRise,
                       archipelago)
                   * MathUtils.SmoothStep(WorldGenerationConfig.IslandSmallStart - drop, 1f, smallNoise))
               * scale * MathUtils.Lerp(WorldGenerationConfig.IslandShoreRiseShare, 1f, offshore);
        return MathF.Min(1f, MathF.Max(large, small) * deep * clear * enabled);
    }
}
