using System;
using VoxelEngine.WorldGen.Sky.Islands;
using VoxelEngine.WorldGen.Sky.Wonders;

namespace VoxelEngine.WorldGen.Sky.Caves;

/// <summary>
/// Where the caves of the sky are: the nearest island with some (<c>/locate</c>) and whether a cell lies in one (the sky's
/// spawns). A pure function of the seed; Dynamic worlds only.
/// </summary>
internal static class SkyCaveSites
{
    /// <summary>The nearest island with caves within <see cref="SkyCaveConfig.LocateBlocks"/> in plan that
    /// <paramref name="skip"/> does not pass over, or null.</summary>
    internal static SkyIslandPlan? TryFindNearest(int x, int y, int z, Func<SkyIslandPlan, bool>? skip = null) =>
        SkyWonderSites.TryFindNearest(SkyCaveCarver.Rolls, plan => plan.Body.Caves != null, x, y, z, SkyCaveConfig.LocateBlocks, skip);

    /// <summary>Whether the cell lies in a cave of a sky island, under its roof.</summary>
    internal static bool Holds(int x, int y, int z)
    {
        if (!SkyBiomes.OnSkyGround) return false;
        var buffer = new SkyIslandBuffer();
        Span<SkyIsland> islands = buffer;
        var count = SkyIslands.CollectIslands(x, z, x, z, islands, y, y);
        for (var k = 0; k < count; k++)
            if (islands[k].Plan?.Body.Caves?.Holds(x, y, z) == true) return true;
        return false;
    }
}
