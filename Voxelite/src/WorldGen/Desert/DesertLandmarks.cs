using System;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Features.Underground;
using VoxelEngine.WorldGen.Structures;
using VoxelEngine.WorldGen.Volcanoes;

namespace VoxelEngine.WorldGen.Desert;

/// <summary>
/// What the desert's hashed ground sites (<see cref="OilPools"/>, <see cref="SaltFlats"/>) keep off: the spawn, the big
/// features (<see cref="FeatureExclusion"/>: the sand sea's core, the pyramids, the volcanoes), the oases, springs, wells,
/// ruins and skeletons. Every test reads a roll or a pure site, never a column, so a site's verdict may ask it while a
/// column is being built.
/// </summary>
internal static class DesertLandmarks
{
    /// <summary>Whether the disc of <paramref name="reach"/> round (x, z) comes within
    /// <see cref="OilPoolConfig.SpawnClearance"/> of the spawn, meets a big feature, or comes within
    /// <see cref="OilPoolConfig.FeatureClearance"/> of another desert landmark.</summary>
    internal static bool Crowd(int x, int z, int reach)
    {
        var far = (long)reach + OilPoolConfig.SpawnClearance;
        if ((long)x * x + (long)z * z <= far * far) return true;
        if (FeatureExclusion.IntersectsDisc(x, z, reach) || VolcanoSites.IntersectsConeDisc(x, z, reach)) return true;
        var clear = reach + OilPoolConfig.FeatureClearance;
        if (OasisGenerator.IntersectsCandidateDisc(x, z, clear)) return true;
        if (WorldFeatureConfig.HotSpringsEnabled && HotSpringGenerator.Meets(x - clear, z - clear, x + clear, z + clear))
            return true;
        return NearWell(x, z, clear) || NearRuin(x, z, clear) || NearSkeleton(x, z, clear);
    }

    // Whether a desert well's footprint lies within reach of (x, z)
    private static bool NearWell(int x, int z, int reach)
    {
        var far = reach + DesertWellGenerator.FootprintRadius;
        const int shift = WorldFeatureConfig.WellCellShift;
        for (var cellX = (x - far) >> shift; cellX <= (x + far) >> shift; cellX++)
        for (var cellZ = (z - far) >> shift; cellZ <= (z + far) >> shift; cellZ++)
            if (DesertWellGenerator.TryGetWell(cellX, cellZ, out var wx, out var wz)
                && Math.Abs(wx - x) <= far && Math.Abs(wz - z) <= far) return true;
        return false;
    }

    // Whether a surface ruin's roll lies within reach of (x, z): the roll alone, so a ruin the ground later refuses still
    // keeps its place clear, and no template is ever picked here
    private static bool NearRuin(int x, int z, int reach)
    {
        var far = reach + RuinPlacement.Reach;
        var shift = WorldFeatureConfig.RuinCellShift;
        for (var cellX = (x - far) >> shift; cellX <= (x + far) >> shift; cellX++)
        for (var cellZ = (z - far) >> shift; cellZ <= (z + far) >> shift; cellZ++)
            if (RuinPlacement.TryRollRuin(StructureKind.Surface, cellX, cellZ, 0, out _, out var rx, out var rz)
                && Math.Abs(rx - x) <= far && Math.Abs(rz - z) <= far) return true;
        return false;
    }

    // Whether a desert skeleton's candidate lies within reach of (x, z)
    private static bool NearSkeleton(int x, int z, int reach)
    {
        var far = reach + DesertSkeletons.Reach;
        var shift = DesertConfig.SkeletonCellShift;
        for (var cellX = (x - far) >> shift; cellX <= (x + far) >> shift; cellX++)
        for (var cellZ = (z - far) >> shift; cellZ <= (z + far) >> shift; cellZ++)
            if (DesertSkeletons.TryGetCandidate(cellX, cellZ, out var s)
                && Math.Abs(s.X - x) <= far && Math.Abs(s.Z - z) <= far) return true;
        return false;
    }
}
