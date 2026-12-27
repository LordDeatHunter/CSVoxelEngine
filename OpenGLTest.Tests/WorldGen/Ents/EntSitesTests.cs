using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Ents;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Ents;

/// <summary>Where the forest ents stand (<see cref="EntSites"/>).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class EntSitesTests : IDisposable
{
    private const int Seed = 1337;
    private const int SearchRings = 7;

    public EntSitesTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(Seed, WorldGenProfile.Dynamic);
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

    private static List<EntSite> Sites()
    {
        var sites = new List<EntSite>();
        for (var cellX = -SearchRings; cellX <= SearchRings; cellX++)
        for (var cellZ = -SearchRings; cellZ <= SearchRings; cellZ++)
            if (EntSites.TryGetSite(cellX, cellZ, out var site)) sites.Add(site);
        return sites;
    }

    [Fact]
    public void ASiteIsAPureFunctionOfItsCellAndTheSeed()
    {
        var before = Sites();
        Assert.True(before.Count > 0, "the search area should hold a spread of ents");
        WorldSeed.Apply(Seed, WorldGenProfile.Dynamic);
        Assert.Equal(before, Sites());
        WorldSeed.Apply(Seed + 1, WorldGenProfile.Dynamic);
        Assert.NotEqual(before, Sites());
    }
}
