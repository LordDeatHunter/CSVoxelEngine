using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Igloos;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Igloos;

/// <summary>The igloos (<see cref="IglooSites"/>, <see cref="IglooBlueprint"/>).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class IglooTests : IDisposable
{
    // A Dynamic world, the only kind with a frozen wasteland; the seed is the scripted scenarios' own
    private const int Seed = 1337;
    private const int SearchRings = 24;

    public IglooTests()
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

    private static List<IglooSite> Sites()
    {
        var sites = new List<IglooSite>();
        for (var cellX = -SearchRings; cellX <= SearchRings; cellX++)
        for (var cellZ = -SearchRings; cellZ <= SearchRings; cellZ++)
            if (IglooSites.TryGetSite(cellX, cellZ, out var site)) sites.Add(site);
        Assert.True(sites.Count > 8, "the search area should hold a spread of igloos");
        return sites;
    }

    // The cells of a site's blueprint, from its center and floor
    private static IEnumerable<(int X, int Y, int Z, ushort Id)> Cells(IglooSite site)
    {
        for (var y = -site.Depth; y <= site.Radius; y++)
        for (var z = -IglooConfig.Reach; z <= IglooConfig.Reach; z++)
        for (var x = -IglooConfig.Reach; x <= IglooConfig.Reach; x++)
        {
            var id = site.Blueprint.At(x, y, z).Id;
            if (id != IglooBlueprint.Keep) yield return (x, y, z, id);
        }
    }

    [Fact]
    public void EveryChunkAnIglooCrossesGeneratesItsOwnPartOfTheOneBlueprint()
    {
        // One with a cellar and one without, so the stamp's whole height band is covered
        var sites = Sites();
        foreach (var site in new[] { sites.First(s => s.Cellar), sites.First(s => !s.Cellar && s.SideDomes != 0) })
        {
            var chunks = new Dictionary<Vector3, Chunk>();
            var mismatches = 0;
            var crossed = new HashSet<Vector3>();
            foreach (var (x, y, z, id) in Cells(site))
            {
                var (wx, wy, wz) = (site.CenterX + x, site.Ground + y, site.CenterZ + z);
                var key = new Vector3(VoxelCoords.WorldToChunk(wx), VoxelCoords.WorldToChunk(wy), VoxelCoords.WorldToChunk(wz));
                if (!chunks.TryGetValue(key, out var chunk))
                {
                    chunks[key] = chunk = new Chunk(null!, key, generateBlockData: false);
                    ChunkTerrainFill.GenerateBlockData(chunk);
                }
                crossed.Add(key);
                var (lx, ly, lz) = VoxelCoords.LocalOf(wx, wy, wz);
                if (chunk.GetLocalBlock(lx, ly, lz) != id) mismatches++;
            }
            Assert.Equal(0, mismatches);
            Assert.True(crossed.Select(c => (c.X, c.Z)).Distinct().Count() > 1, "the igloo should cross a chunk border");
        }
    }
}
