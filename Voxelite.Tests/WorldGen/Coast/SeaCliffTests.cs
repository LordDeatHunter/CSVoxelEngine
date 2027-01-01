using System.Collections.Generic;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Coast;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Coast;

/// <summary>The sea cliffs' rules (<see cref="SeaCliffs"/>, <see cref="SeaCliffSites"/>, <see
/// cref="SeaCliffCarver"/>).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SeaCliffTests
{
    [Fact]
    public void SitesAreAPureFunctionOfTheirCellAndTheSeed()
    {
        TestContent.EnsureLoaded();
        try
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            var first = SiteWindow();
            WorldSeed.Apply(WorldSeed.Default + 7, WorldGenProfile.Dynamic);
            var other = SiteWindow();
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            Assert.NotEmpty(first);
            Assert.Equal(first, SiteWindow());
            Assert.NotEqual(first, other);
        }
        finally { WorldSeed.Apply(WorldSeed.Default); }
    }

    private static List<SeaCliffSite> SiteWindow()
    {
        var sites = new List<SeaCliffSite>();
        for (var gx = -20; gx <= 20; gx++)
        for (var gz = -20; gz <= 20; gz++)
        {
            var site = SeaCliffSites.SiteAt(gx, gz);
            if (site.Exists) sites.Add(site);
        }
        return sites;
    }
}
