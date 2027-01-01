using System;
using System.Linq;
using VoxelEngine.WorldGen.Dens;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Dens;

/// <summary>The spider dens (<see cref="SpiderDenSites"/>, <see cref="SpiderDenStamp"/>).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SpiderDenTests : IDisposable
{
    public SpiderDenTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
    }

    public void Dispose()
    {
        try
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
        catch (InvalidOperationException)
        {
        }
    }

    private static DenSite NearestDen()
    {
        Assert.True(SpiderDenSites.TryFindNearest(0, 0, SpiderDenConfig.LocateRings, out var site), "no den near the origin");
        return site;
    }

    [Fact]
    public void ASiteIsAPureFunctionOfItsCellAndTheSeedAndStaysSealedAboveTheBarrier()
    {
        var site = NearestDen();
        SpiderDenSites.ResetCache();
        Assert.True(SpiderDenSites.TryGetSite(site.CellX, site.CellZ, out var again));
        Assert.Equal((site.CenterX, site.CenterY, site.CenterZ, site.FloorY, site.Hash),
            (again.CenterX, again.CenterY, again.CenterZ, again.FloorY, again.Hash));
        Assert.Equal(site.Cracks.SelectMany(c => c.Nodes), again.Cracks.SelectMany(c => c.Nodes));

        Assert.True(site.CenterY + site.RadiusUp <= RuinPlacementHeight(site) - SpiderDenConfig.Cover);
        Assert.True(site.FloorY > WorldGenerationConfig.BarrierTopY);
        Assert.InRange(site.Cracks.Length, SpiderDenConfig.MinCracks, SpiderDenConfig.MaxCracks);
    }

    private static int RuinPlacementHeight(DenSite site) =>
        VoxelEngine.WorldGen.Structures.RuinPlacement.HeightAt(site.CenterX, site.CenterZ);
}
