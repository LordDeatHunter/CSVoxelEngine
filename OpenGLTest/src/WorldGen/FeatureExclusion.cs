using VoxelEngine.WorldGen.Pyramids;
using VoxelEngine.WorldGen.Ranges;
using VoxelEngine.WorldGen.Shrines;
using VoxelEngine.WorldGen.Volcanoes;

namespace VoxelEngine.WorldGen;

/// <summary>Whole-footprint exclusion shared by existing surface writers. The erg rule is
/// unchanged; Dynamic volcanoes additionally reserve only their owned caldera guard, a desert
/// pyramid its whole reach (the dunes and the approach included), a jungle shrine the ground it stands on and a trailed range its trails.</summary>
internal static class FeatureExclusion
{
    internal static bool Intersects(int minX, int minZ, int maxX, int maxZ) =>
        TerrainErg.Intersects(minX, minZ, maxX, maxZ)
        || VolcanoSites.IntersectsGuard(minX, minZ, maxX, maxZ)
        || PyramidPlacement.Meets(minX, minZ, maxX, maxZ)
        || JungleShrinePlacement.MeetsSurface(minX, minZ, maxX, maxZ)
        || TrailRanges.HasTrailIn(minX, minZ, maxX, maxZ);

    internal static bool IntersectsDisc(int x, int z, int radius) =>
        TerrainErg.IntersectsDisc(x, z, radius)
        || VolcanoSites.IntersectsGuardDisc(x, z, radius)
        || PyramidPlacement.Meets(x - radius, z - radius, x + radius, z + radius)
        || JungleShrinePlacement.MeetsSurface(x - radius, z - radius, x + radius, z + radius)
        || TrailRanges.HasTrailIn(x - radius, z - radius, x + radius, z + radius);
}
