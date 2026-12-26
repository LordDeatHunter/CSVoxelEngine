using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Commands.Definitions;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Ents;
using VoxelEngine.WorldGen.Structures;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Ents;

/// <summary>
/// Where the forest ents stand (<see cref="EntSites"/>): a pure function of the cell and the seed, only in the forest, on
/// level dry ground clear of the spawn and of every surface structure, with no worldgen tree in its crown; none in a Legacy
/// world; and <c>/locate ent</c> names the nearest one that was not slain.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class EntSitesTests : IDisposable
{
    private const int Seed = 1337;
    private const int SearchRings = 14;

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
        Assert.True(before.Count > 5, "the search area should hold a spread of ents");
        WorldSeed.Apply(Seed, WorldGenProfile.Dynamic);
        Assert.Equal(before, Sites());
        WorldSeed.Apply(Seed + 1, WorldGenProfile.Dynamic);
        Assert.NotEqual(before, Sites());
    }

    [Fact]
    public void EveryEntStandsInTheForestOnLevelGroundClearOfTheSpawnTheStructuresAndOtherTrees()
    {
        foreach (var site in Sites())
        {
            Assert.Equal(Biome.Forest, TerrainGenerator.BiomeAt(site.X, site.Z));
            Assert.Equal(RuinPlacement.HeightAt(site.X, site.Z), site.Ground);
            Assert.True(new Vector2(site.X, site.Z).Length() >= ForestEntConfig.SpawnClearRadius);
            Assert.False(SurfaceStructureFootprints.Meets(site.X, site.Z, site.X, site.Z));
            const int clear = ForestEntConfig.TreeClearRadius;
            for (var dx = -clear; dx <= clear; dx++)
            for (var dz = -clear; dz <= clear; dz++)
                Assert.False(TreeGenerator.TryGetTree(site.X + dx, site.Z + dz, out _, out _));
        }
    }

    [Fact]
    public void ALegacyWorldHasNone()
    {
        WorldSeed.Apply(Seed, WorldGenProfile.Legacy);
        Assert.Empty(Sites());
        Assert.False(StructureLocator.TryFindEnt(0, 0, ForestEntConfig.LocateRings, out _));
    }

    [Fact]
    public void LocateNamesTheNearestAndPassesOverASlainOne()
    {
        Assert.True(StructureLocator.TryFindEnt(0, 0, ForestEntConfig.LocateRings, out var nearest));
        var closest = Sites().Min(site => new Vector2(site.X, site.Z).Length());
        Assert.Equal(closest, (float)nearest.Distance, 0.01f);
        var (text, link) = LocateCommand.Ent(new Vector3(0.5f, 80f, 0.5f), null);
        Assert.NotNull(link);
        Assert.Contains(nearest.X.ToString(), text);

        var slain = (EntSites.CellOf(nearest.X), EntSites.CellOf(nearest.Z));
        Assert.True(StructureLocator.TryFindEnt(0, 0, ForestEntConfig.LocateRings, out var next, (x, z) => (x, z) == slain));
        Assert.True(next.Distance >= nearest.Distance);
        Assert.NotEqual((nearest.X, nearest.Z), (next.X, next.Z));
    }
}
