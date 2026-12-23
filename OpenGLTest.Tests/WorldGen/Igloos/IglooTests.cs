using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Features.Underground;
using VoxelEngine.WorldGen.Igloos;
using VoxelEngine.WorldGen.Structures;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Igloos;

/// <summary>
/// The igloos (<see cref="IglooSites"/>, <see cref="IglooBlueprint"/>): a site is a pure function of its cell and the
/// seed, standing on level, dry, cold ground; every chunk an igloo crosses stamps exactly its own part of the one
/// blueprint, so the generated world holds the whole igloo with no cross-chunk write; every igloo has its fire pit,
/// lamps, a chest and an open way in through the tunnel, a lived-in one a hoard and an abandoned one none; and the
/// frozen wasteland holds far more of them than the taiga.
/// </summary>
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

    private static ushort Id(string block) => ContentRegistry.RequireBlock(block).Id;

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
    public void ASiteIsAPureFunctionOfItsCellAndTheSeed()
    {
        var sites = Sites();
        var before = sites.Select(s => (s.CenterX, s.CenterZ, s.Ground, s.Radius, s.Entrance, s.TunnelLength, s.SideDomes,
            s.Cellar, s.LivedIn, s.Hash)).ToList();
        var cells = Cells(sites[0]).ToList();

        WorldSeed.Apply(Seed, WorldGenProfile.Dynamic);
        var again = Sites();
        Assert.Equal(before, again.Select(s => (s.CenterX, s.CenterZ, s.Ground, s.Radius, s.Entrance, s.TunnelLength,
            s.SideDomes, s.Cellar, s.LivedIn, s.Hash)));
        Assert.Equal(cells, Cells(again[0]));

        WorldSeed.Apply(Seed + 1, WorldGenProfile.Dynamic);
        Assert.NotEqual(before, Sites().Select(s => (s.CenterX, s.CenterZ, s.Ground, s.Radius, s.Entrance, s.TunnelLength,
            s.SideDomes, s.Cellar, s.LivedIn, s.Hash)));
    }

    [Fact]
    public void AnIglooStandsOnLevelDryColdGroundClearOfOtherStructures()
    {
        foreach (var site in Sites())
        {
            Assert.Contains(TerrainGenerator.BiomeAt(site.CenterX, site.CenterZ), new[] { Biome.Frozen, Biome.Taiga });
            Assert.Equal(RuinPlacement.HeightAt(site.CenterX, site.CenterZ), site.Ground);
            // The hall's disc: no water and no step a brick foundation could not hide (a frost crack is one)
            for (var dx = -site.Radius; dx <= site.Radius; dx += IglooConfig.SampleStep)
            for (var dz = -site.Radius; dz <= site.Radius; dz += IglooConfig.SampleStep)
            {
                if (dx * dx + dz * dz > site.Radius * site.Radius) continue;
                var height = RuinPlacement.HeightAt(site.CenterX + dx, site.CenterZ + dz);
                Assert.InRange(height, site.Ground - IglooConfig.MaxStep, site.Ground + IglooConfig.MaxStep);
                Assert.False(TerrainGenerator.IsWaterColumn(site.CenterX + dx, site.CenterZ + dz, height));
            }
            Assert.False(SurfaceStructureFootprints.MeetsOthers(site.CenterX - site.Radius, site.CenterZ - site.Radius,
                site.CenterX + site.Radius, site.CenterZ + site.Radius));
            // No hot spring's bowl under the hall, its side domes or its tunnel
            Assert.False(HotSpringGenerator.Meets(site.CenterX - IglooConfig.Reach, site.CenterZ - IglooConfig.Reach,
                site.CenterX + IglooConfig.Reach, site.CenterZ + IglooConfig.Reach));
            // A center keeps its whole footprint inside its own cell, so a chunk reads at most its own cells' igloos
            Assert.Equal(site.CellX, IglooSites.CellOf(site.CenterX - IglooConfig.Reach));
            Assert.Equal(site.CellX, IglooSites.CellOf(site.CenterX + IglooConfig.Reach));
            Assert.Equal(site.CellZ, IglooSites.CellOf(site.CenterZ - IglooConfig.Reach));
            Assert.Equal(site.CellZ, IglooSites.CellOf(site.CenterZ + IglooConfig.Reach));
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

    [Fact]
    public void AStampWritesNothingOutsideItsOwnChunkAndNothingWhereNoIglooReaches()
    {
        var site = Sites()[0];
        // The chunk holding the hall's center: a stamp into it changes cells, and the same stamp twice changes nothing more
        var corner = (X: VoxelCoords.WorldToChunk(site.CenterX) * Chunk.Size, Y: VoxelCoords.WorldToChunk(site.Ground + 1) * Chunk.Size,
            Z: VoxelCoords.WorldToChunk(site.CenterZ) * Chunk.Size);
        var blocks = new ushort[Chunk.Size * Chunk.Size * Chunk.Size];
        Array.Fill(blocks, Id("stone"));
        byte[]? state = null;
        IglooSites.Stamp(blocks, ref state, corner.X, corner.Y, corner.Z);
        Assert.Contains(BlockType.Air, blocks);
        var once = (ushort[])blocks.Clone();
        IglooSites.Stamp(blocks, ref state, corner.X, corner.Y, corner.Z);
        Assert.Equal(once, blocks);

        // A chunk far over the dome is out of its band and stays untouched
        var high = new ushort[blocks.Length];
        Array.Fill(high, Id("stone"));
        IglooSites.Stamp(high, ref state, corner.X, corner.Y + Chunk.Size * 4, corner.Z);
        Assert.All(high, id => Assert.Equal(Id("stone"), id));
        Assert.False(IglooSites.Band(site.Ground, site.Ground).Reaches(corner.Y + Chunk.Size * 4));
    }

    [Fact]
    public void EveryIglooHasItsFirePitLampsAChestAndAnOpenWayIn()
    {
        var sites = Sites();
        Assert.Contains(sites, s => s.LivedIn);
        Assert.Contains(sites, s => !s.LivedIn);
        Assert.Contains(sites, s => s.Cellar);
        Assert.Contains(sites, s => s.SideDomes != 0);
        foreach (var site in sites)
        {
            var plan = site.Blueprint;
            var counts = Cells(site).GroupBy(c => c.Id).ToDictionary(g => g.Key, g => g.Count());
            // The fire that warms the hall, on its hearth in the middle
            Assert.Equal(Id("brazier"), plan.At(0, 1, 0).Id);
            Assert.True(BlockType.ById[Id("brazier")]!.WarmRadius > 0, "the fire pit should warm the hall");
            Assert.True(counts.GetValueOrDefault(Id("igloo_lamp")) >= 4, "a hall should be lit by a lamp in each quarter");
            Assert.True(counts.GetValueOrDefault(Id("igloo_chest")) + counts.GetValueOrDefault(Id("igloo_hoard_chest")) >= 1);
            // A yeti's hoard only where a yeti lives; an empty hall has fallen in a little instead
            Assert.Equal(site.LivedIn ? 1 : 0, counts.GetValueOrDefault(Id("igloo_hoard_chest")));

            // The way in: nothing solid at foot or head height from the doorstep through the wall to the fire (a pelt
            // or drifted snow on the floor is walked over)
            var (ox, oz) = site.Out;
            for (var step = 2; step <= site.Radius + site.TunnelLength + 1; step++)
            {
                Assert.False(BlockType.IsSolid(plan.At(ox * step, 1, oz * step).Id));
                Assert.Equal(BlockType.Air, plan.At(ox * step, 2, oz * step).Id);
            }
            // And a roof over the tunnel where it runs past the hall
            Assert.Equal(Id("igloo_bricks"), plan.At(ox * (site.Radius + 1), 3, oz * (site.Radius + 1)).Id);
        }
    }

    [Fact]
    public void TheDomeIsARoundShellOfBricksOverAnOpenHall()
    {
        var site = Sites().First(s => s.LivedIn);
        var plan = site.Blueprint;
        var (ox, oz) = site.Out;
        // Straight up from the floor's middle ring: air, then the shell; the four sides are as far out as each other
        Assert.Equal(BlockType.Air, plan.At(0, site.Radius - 2, 0).Id);
        foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
        {
            Assert.Equal(BlockType.Air, plan.At(dx * (site.Radius - 3), 3, dz * (site.Radius - 3)).Id);
        }
        Assert.Equal(Id("igloo_bricks"), plan.At(-ox * site.Radius, 1, -oz * site.Radius).Id);
        // The shell is one brick thick and closes over the hall: straight up from the fire it is air to the roof
        var roof = Enumerable.Range(2, site.Radius).First(y => plan.At(1, y, 1).Id != BlockType.Air);
        Assert.Equal(Id("igloo_bricks"), plan.At(1, roof, 1).Id);
        Assert.InRange(roof, site.Radius - 1, site.Radius);
    }

    [Fact]
    public void TheFrozenWastelandHoldsFarMoreIgloosThanTheTaiga()
    {
        var (frozenCells, frozenIgloos, taigaCells, taigaIgloos) = (0, 0, 0, 0);
        for (var cellX = -SearchRings; cellX <= SearchRings; cellX++)
        for (var cellZ = -SearchRings; cellZ <= SearchRings; cellZ++)
        {
            var biome = TerrainGenerator.BiomeAt(cellX * IglooConfig.CellBlocks + IglooConfig.CellBlocks / 2,
                cellZ * IglooConfig.CellBlocks + IglooConfig.CellBlocks / 2);
            var has = IglooSites.TryGetSite(cellX, cellZ, out _);
            if (biome == Biome.Frozen)
            {
                frozenCells++;
                if (has) frozenIgloos++;
            }
            else if (biome == Biome.Taiga)
            {
                taigaCells++;
                if (has) taigaIgloos++;
            }
        }
        Assert.True(frozenCells > 20 && taigaCells > 20, "the search area should hold both biomes");
        Assert.True(taigaIgloos > 0, "a few igloos should stand in the taiga's snow");
        Assert.True((double)frozenIgloos / frozenCells > 2.0 * taigaIgloos / taigaCells,
            $"frozen {frozenIgloos}/{frozenCells}, taiga {taigaIgloos}/{taigaCells}");
    }

    [Fact]
    public void AColumnInsideAnIglooFindsItAndTheNearestSearchAgrees()
    {
        var site = Sites()[0];
        Assert.True(IglooSites.TryFindAt(site.CenterX, site.CenterZ, out var found));
        Assert.Equal((site.CellX, site.CellZ), (found.CellX, found.CellZ));
        Assert.True(IglooSites.TryFindNearest(site.CenterX + 3, site.CenterZ - 2, 1, out var nearest));
        Assert.Equal((site.CellX, site.CellZ), (nearest.CellX, nearest.CellZ));
        Assert.True(IglooSites.Meets(site.CenterX, site.CenterZ, site.CenterX, site.CenterZ));
        Assert.True(StructureLocator.TryFindIgloo(site.CenterX, site.CenterZ, 1, out var location));
        var door = site.Doorstep;
        Assert.Equal((door.X, door.Y, door.Z), (location.LandX, location.LandFeetY, location.LandZ));
    }
}
