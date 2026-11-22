using System;
using VoxelEngine.Content;

namespace VoxelEngine.WorldGen.Ocean;

/// <summary>
/// The rule of what covers the Dynamic sea floor, shared by the near stamp (<see cref="OceanSediment"/>),
/// the formation caps and the far LOD. Flat ground is soft: sand on the shelf, clay and mud down
/// the slopes, mud in the basins and silt in the abyss, each broken by patches of its neighbors,
/// with the zone borders dithered so they are not contour lines. Stone shows only where the floor
/// is steep and in the occasional outcrop region. A pure function of position, depth, slope and
/// the seed.
/// </summary>
internal static class OceanSediments
{
    private static FastNoiseLite Patch;
    private static FastNoiseLite Region;
    private static ushort[]? _blocks;

    static OceanSediments() => Reseed();

    /// <summary>Builds the fields from the current seed: once statically, and again by <see cref="WorldSeed.Apply"/>.</summary>
    internal static void Reseed()
    {
        Patch = TerrainNoise.MakeNoise(219, WorldFeatureConfig.OceanSedimentPatchFrequency, octaves: 2);
        Region = TerrainNoise.MakeNoise(220, WorldFeatureConfig.OceanRockRegionFrequency);
    }

    /// <summary>
    /// The cover of the sea column (x, z) whose floor lies <paramref name="depth"/> blocks under the
    /// sea and steps <paramref name="slope"/> blocks to its steepest neighbor.
    /// </summary>
    internal static OceanSedimentKind Select(int x, int z, int depth, int slope) =>
        Classify(depth, slope, Patch.GetNoise(x, z),
            // The same field read far away is an independent value for the zone dither
            Patch.GetNoise(x + 517f, z - 233f), Region.GetNoise(x, z));

    /// <summary>
    /// The rule from its sampled inputs (<paramref name="patch"/>, <paramref name="dither"/> and
    /// <paramref name="region"/> are noise values in -1..1): steep ground is rock and a single step
    /// may hold scree; flat ground inside an outcrop region is rock; everything else is the soft
    /// cover of its depth zone, the zone picked at a depth shifted by the dither.
    /// </summary>
    internal static OceanSedimentKind Classify(int depth, int slope, float patch, float dither, float region)
    {
        if (slope >= WorldFeatureConfig.OceanRockSlope) return OceanSedimentKind.Rock;
        if (slope >= 1 && patch > WorldFeatureConfig.OceanScreePatch) return OceanSedimentKind.Gravel;
        if (region > WorldFeatureConfig.OceanRockRegionThreshold) return OceanSedimentKind.Rock;

        var zoneDepth = depth + dither * WorldFeatureConfig.OceanSedimentZoneDither;
        if (zoneDepth < WorldFeatureConfig.OceanShelfDepth)
            return patch > WorldFeatureConfig.OceanShellSandPatch ? OceanSedimentKind.ShellSand
                : patch < -WorldFeatureConfig.OceanShelfGravelPatch ? OceanSedimentKind.Gravel
                : OceanSedimentKind.Sand;
        if (zoneDepth < WorldFeatureConfig.OceanSlopeDepth)
            return patch > WorldFeatureConfig.OceanClayPatch ? OceanSedimentKind.Clay
                : patch < -WorldFeatureConfig.OceanSlopeSandPatch ? OceanSedimentKind.Sand
                : OceanSedimentKind.Mud;
        if (zoneDepth < WorldFeatureConfig.OceanBasinDepth)
            return patch > WorldFeatureConfig.OceanBasinSiltPatch ? OceanSedimentKind.Silt
                : patch < -WorldFeatureConfig.OceanBasinGravelPatch ? OceanSedimentKind.Gravel
                : OceanSedimentKind.Mud;
        return OceanSedimentKind.Silt;
    }

    /// <summary>The block a cover is made of.</summary>
    internal static ushort BlockFor(OceanSedimentKind kind) => (_blocks ??= ResolveBlocks())[(int)kind];

    /// <summary>
    /// Whether a floor cell is one the sediment stamp lays or the base fill left: what the habitat
    /// floors may replace.
    /// </summary>
    internal static bool IsFloorBlock(ushort id) => Array.IndexOf(_blocks ??= ResolveBlocks(), id) >= 0;

    /// <summary>The far LOD's floor code of a cover: the base fill's 0 sand, 1 gravel and 2 stone, then generated-only codes.</summary>
    internal static byte LodCode(OceanSedimentKind kind) => kind switch
    {
        OceanSedimentKind.Sand => 0,
        OceanSedimentKind.Gravel => 1,
        OceanSedimentKind.ShellSand => 11,
        OceanSedimentKind.Clay => 12,
        OceanSedimentKind.Mud => 13,
        OceanSedimentKind.Silt => 14,
        _ => 2,
    };

    // Indexed by OceanSedimentKind
    private static ushort[] ResolveBlocks() =>
    [
        TerrainGenerator.SandBlock,
        ContentRegistry.RequireBlock("shell_sand").Id,
        TerrainGenerator.GravelBlock,
        ContentRegistry.RequireBlock("sea_clay").Id,
        TerrainGenerator.MudBlock,
        ContentRegistry.RequireBlock("silt").Id,
        TerrainGenerator.RockBlock,
    ];
}
