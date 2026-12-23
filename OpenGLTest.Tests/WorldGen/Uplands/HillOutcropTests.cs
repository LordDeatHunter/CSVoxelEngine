using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Structures;
using VoxelEngine.WorldGen.Uplands;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.WorldGen.Uplands;

/// <summary>
/// Hill outcrops (<see cref="HillOutcrops"/>, <see cref="OutcropShape"/>, <see cref="HillOutcropStamp"/>): Dynamic-only
/// tilted, half-buried stone ribs on the dry grass slopes of the forest, taiga and steppe, away from the spawn, every
/// part of the rock hanging on its buried base, stamped identically from every chunk it reaches, with trees, boulders,
/// logs and structures kept off it and no plant left floating beside it.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class HillOutcropTests(ITestOutputHelper output)
{
    private const int SearchCells = 220;

    private static void WithSeed(WorldGenProfile profile, Action body)
    {
        TestContent.EnsureLoaded();
        var previousSeed = WorldSeed.Value;
        var previousProfile = WorldSeed.Profile;
        try
        {
            WorldSeed.Apply(WorldSeed.Default, profile);
            body();
        }
        finally { WorldSeed.Apply(previousSeed, previousProfile); }
    }

    // The accepted outcrops in a square of cells round the origin, nearest first
    private static List<OutcropSite> Sites(int cells, int max)
    {
        var sites = new List<OutcropSite>();
        for (var ring = 0; ring <= cells && sites.Count < max; ring++)
        for (var gx = -ring; gx <= ring; gx++)
        for (var gz = -ring; gz <= ring; gz++)
        {
            if (Math.Max(Math.Abs(gx), Math.Abs(gz)) != ring) continue;
            var site = HillOutcrops.SiteAt(gx, gz);
            if (site.Exists) sites.Add(site);
        }
        return sites;
    }

    private static ColumnData Column(int x, int z) => ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift);

    private static int Index(int x, int z) => ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask);

    private static int HeightAt(int x, int z) => Column(x, z).Heights[Index(x, z)];

    // Generated chunks by chunk coordinate, each filled once
    private sealed class World
    {
        private readonly Dictionary<(int, int, int), Chunk> _chunks = new();

        internal ushort BlockAt(int x, int y, int z)
        {
            var key = (x >> Chunk.SizeShift, y >> Chunk.SizeShift, z >> Chunk.SizeShift);
            if (!_chunks.TryGetValue(key, out var chunk))
            {
                chunk = new Chunk(null!, new Vector3(key.Item1, key.Item2, key.Item3), generateBlockData: false);
                ChunkTerrainFill.GenerateBlockData(chunk);
                _chunks[key] = chunk;
            }
            return chunk.GetLocalBlock(x & Chunk.SizeMask, y & Chunk.SizeMask, z & Chunk.SizeMask);
        }
    }

    [Fact]
    public void ALegacyWorldHasNoOutcrops()
    {
        WithSeed(WorldGenProfile.Legacy, () =>
        {
            for (var gx = -60; gx <= 60; gx += 3)
            for (var gz = -60; gz <= 60; gz += 3)
                Assert.False(HillOutcrops.SiteAt(gx, gz).Exists);
            for (var x = -2000; x <= 2000; x += 37)
            for (var z = -2000; z <= 2000; z += 41)
                Assert.False(HillOutcrops.IsNear(x, z));
        });
    }

    [Fact]
    public void OutcropsStandOnDryGrassBiomeGroundAwayFromTheSpawn()
    {
        WithSeed(WorldGenProfile.Dynamic, () =>
        {
            var sites = Sites(SearchCells, 60);
            Assert.NotEmpty(sites);
            foreach (var site in sites)
            {
                output.WriteLine($"outcrop at {site.CenterX},{site.GroundY},{site.CenterZ}: {site.Count} cells, radius {site.Radius:0.0}, top {site.MaxY - site.GroundY} over the ground, {TerrainGenerator.BiomeAt(site.CenterX, site.CenterZ)}");
                Assert.True(TerrainGenerator.BiomeAt(site.CenterX, site.CenterZ) is Biome.Forest or Biome.Taiga or Biome.Steppe,
                    $"outcrop at {site.CenterX},{site.CenterZ} in {TerrainGenerator.BiomeAt(site.CenterX, site.CenterZ)}");
                Assert.False(TerrainGenerator.IsWaterColumn(site.CenterX, site.CenterZ, site.GroundY));
                // No part of the rock reaches into the spawn clearing
                for (var i = 0; i < site.Count; i++)
                {
                    var d = MathF.Sqrt((float)site.X[i] * site.X[i] + (float)site.Z[i] * site.Z[i]);
                    Assert.True(d >= UplandsConfig.HillOutcropSpawnClearRadius, "an outcrop cell lies in the spawn clearing");
                    var column = Column(site.X[i], site.Z[i]);
                    var li = Index(site.X[i], site.Z[i]);
                    Assert.False(column.WaterLevel[li] > column.Bed[li], "an outcrop cell stands in a water column");
                }
                Assert.False(SurfaceStructureFootprints.Meets(site.MinX, site.MinZ, site.MaxX, site.MaxZ),
                    "a surface structure footprint meets an outcrop");
            }
        });
    }

    [Fact]
    public void EveryCellStandsOnTheGroundOrTheRockAndStaysInReach()
    {
        WithSeed(WorldGenProfile.Dynamic, () =>
        {
            var sites = Sites(SearchCells, 60);
            var (ribs, tallest) = (0, 0);
            foreach (var site in sites)
            {
                var cells = new HashSet<(int, int, int)>();
                for (var i = 0; i < site.Count; i++) cells.Add((site.X[i], site.Y[i], site.Z[i]));

                // Supported: at or under the column's ground, resting on it, or on a supported cell (judged bottom-up)
                bool Supported(int x, int y, int z) =>
                    cells.Contains((x, y, z)) && (y <= HeightAt(x, z) + 1 || Supported(x, y - 1, z));

                var rise = 0;
                for (var i = 0; i < site.Count; i++)
                {
                    int x = site.X[i], y = site.Y[i], z = site.Z[i];
                    var ground = HeightAt(x, z);
                    Assert.Equal(y > ground, site.AboveGround[i]);
                    Assert.True(y >= ground - UplandsConfig.HillOutcropBurial, "a cell lies deeper than the burial");
                    var band = HillOutcropStamp.WriteBand(Column(x, z),
                        ChunkTerrainFill.NeighborhoodHeights(x >> Chunk.SizeShift, z >> Chunk.SizeShift).Max);
                    Assert.True(band.Contains(y), $"cell {x},{y},{z} lies outside its chunk column's write band");
                    Assert.True(Math.Abs(x - site.CenterX) <= HillOutcrops.Reach && Math.Abs(z - site.CenterZ) <= HillOutcrops.Reach,
                        "a cell lies out of reach");
                    rise = Math.Max(rise, y - site.GroundY);
                    // Never floating or overhanging: every cell rests on the ground or on another cell of the rock
                    Assert.True(Supported(x, y, z),
                        $"cell {x},{y},{z} of the outcrop at {site.CenterX},{site.CenterZ} hangs in the air");
                }
                Assert.True(rise >= 1, "the rock shows over the ground");
                tallest = Math.Max(tallest, rise);
                if (rise >= 3) ribs++;
            }
            output.WriteLine($"{sites.Count} outcrops, {ribs} rising 3+ blocks, tallest {tallest}");
            Assert.True(ribs > 0, "some outcrops are tall ribs");
        });
    }

    [Fact]
    public void ASiteIsTheSameFromEveryChunkItReaches()
    {
        WithSeed(WorldGenProfile.Dynamic, () =>
        {
            var leaves = new HashSet<ushort>();
            foreach (var block in BlockType.ById)
                if (block is not null && block.Name.Contains("Leaves", StringComparison.OrdinalIgnoreCase)) leaves.Add(block.Id);

            var crossing = 0;
            foreach (var site in Sites(SearchCells, 40))
            {
                var crosses = site.MinX >> Chunk.SizeShift != site.MaxX >> Chunk.SizeShift
                              || site.MinZ >> Chunk.SizeShift != site.MaxZ >> Chunk.SizeShift
                              || site.MinY >> Chunk.SizeShift != site.MaxY >> Chunk.SizeShift;
                if (!crosses) continue;
                crossing++;
                var world = new World();
                for (var i = 0; i < site.Count; i++)
                {
                    var id = world.BlockAt(site.X[i], site.Y[i], site.Z[i]);
                    if (id == site.Block[i]) continue;
                    // Only a crown's leaves above the ground, or a cave's air under it, keep their cell
                    Assert.True(site.AboveGround[i] ? leaves.Contains(id) : id == BlockType.Air,
                        $"cell {site.X[i]},{site.Y[i]},{site.Z[i]} of the outcrop at {site.CenterX},{site.CenterZ} holds {BlockType.ById[id]?.Name}");
                }
                if (crossing >= 6) break;
            }
            Assert.True(crossing > 0, "some outcrops cross a chunk border");
        });
    }

    [Fact]
    public void NoPlantFloatsAndNoTrunkRootsBesideTheRock()
    {
        WithSeed(WorldGenProfile.Dynamic, () =>
        {
            foreach (var site in Sites(SearchCells, 8))
            {
                var world = new World();
                var clear = (int)MathF.Ceiling(site.Radius + UplandsConfig.HillOutcropClearance);
                for (var x = site.MinX - 1; x <= site.MaxX + 1; x++)
                for (var z = site.MinZ - 1; z <= site.MaxZ + 1; z++)
                {
                    float dx = x - site.CenterX, dz = z - site.CenterZ;
                    if (dx * dx + dz * dz <= clear * clear)
                        Assert.False(TreeGenerator.TryGetSite(x, z, out _, out _), $"a tree roots beside the outcrop at {x},{z}");
                    for (var y = site.MinY; y <= site.MaxY + 1; y++)
                    {
                        var id = world.BlockAt(x, y, z);
                        if (id == BlockType.Air || BlockType.IsSolid(id) || BlockType.IsFluid(id) || BlockType.IsClimbable(id))
                            continue;
                        // A tall plant's top stands on its own bottom half, so anything but air or a fluid holds it
                        var below = world.BlockAt(x, y - 1, z);
                        Assert.True(below != BlockType.Air && !BlockType.IsFluid(below),
                            $"{BlockType.ById[id]?.Name} at {x},{y},{z} floats beside the outcrop at {site.CenterX},{site.CenterZ}");
                    }
                }
            }
        });
    }

    [Fact]
    public void ASiteIsAPureFunctionOfItsCellAndTheSeed()
    {
        WithSeed(WorldGenProfile.Dynamic, () =>
        {
            var first = Sites(SearchCells, 10);
            HillOutcrops.ResetCache();
            var second = Sites(SearchCells, 10);
            Assert.Equal(first.Count, second.Count);
            for (var s = 0; s < first.Count; s++)
            {
                Assert.NotSame(first[s], second[s]);
                Assert.Equal(first[s].X, second[s].X);
                Assert.Equal(first[s].Y, second[s].Y);
                Assert.Equal(first[s].Z, second[s].Z);
                Assert.Equal(first[s].Block, second[s].Block);
            }
        });
    }
}
