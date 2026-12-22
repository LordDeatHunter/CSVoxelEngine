using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Structures;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.WorldGen.Features;

/// <summary>
/// Big boulders (<see cref="BigBoulders"/>, <see cref="BoulderShape"/>, <see cref="BigBoulderStamp"/>): Dynamic-only
/// faceted rocks and clusters sunk into the overworld, away from the spawn and the structures, never hanging over a
/// drop, stamped identically from every chunk they reach, with tree trunks kept off them.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class BigBoulderTests(ITestOutputHelper output)
{
    private const int SearchCells = 40;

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

    // The accepted clusters in a square of cells round the origin, nearest first
    private static List<BoulderSite> Sites(int cells, int max)
    {
        var sites = new List<BoulderSite>();
        for (var ring = 0; ring <= cells && sites.Count < max; ring++)
        for (var gx = -ring; gx <= ring; gx++)
        for (var gz = -ring; gz <= ring; gz++)
        {
            if (Math.Max(Math.Abs(gx), Math.Abs(gz)) != ring) continue;
            var site = BigBoulders.SiteAt(gx, gz);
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
    public void ALegacyWorldHasNoBigBoulders()
    {
        WithSeed(WorldGenProfile.Legacy, () =>
        {
            for (var gx = -30; gx <= 30; gx += 2)
            for (var gz = -30; gz <= 30; gz += 2)
                Assert.False(BigBoulders.SiteAt(gx, gz).Exists);
            for (var x = -1500; x <= 1500; x += 37)
            for (var z = -1500; z <= 1500; z += 41)
                Assert.False(BigBoulders.IsNear(x, z));
        });
    }

    [Fact]
    public void RocksStandOnFirmGroundAwayFromTheSpawnAndTheStructures()
    {
        WithSeed(WorldGenProfile.Dynamic, () =>
        {
            var sites = Sites(SearchCells, 400);
            Assert.NotEmpty(sites);
            var (tall, wet) = (0, 0);
            foreach (var site in sites)
            {
                var cells = new HashSet<(int, int, int)>();
                for (var i = 0; i < site.Count; i++) cells.Add((site.X[i], site.Y[i], site.Z[i]));

                var rise = 0;
                var inWater = false;
                for (var i = 0; i < site.Count; i++)
                {
                    int x = site.X[i], y = site.Y[i], z = site.Z[i];
                    var column = Column(x, z);
                    var li = Index(x, z);
                    var ground = column.Heights[li];
                    Assert.Equal(y > ground, site.AboveGround[i]);
                    Assert.True(y >= ground - BoulderConfig.BigBoulderBurial, "a cell lies deeper than the burial");
                    Assert.False(column.LavaPool[li], "a rock stands in lava");
                    var band = BigBoulderStamp.WriteBand(column,
                        ChunkTerrainFill.NeighborhoodHeights(x >> Chunk.SizeShift, z >> Chunk.SizeShift).Max);
                    Assert.True(band.Contains(y), $"cell {x},{y},{z} lies outside its chunk column's write band");
                    var d = MathF.Sqrt((float)x * x + (float)z * z);
                    Assert.True(d >= BoulderConfig.BigBoulderSpawnClearRadius, "a rock cell lies in the spawn clearing");
                    // Never hanging: every cell above the ground rests on the ground or on another cell of the cluster
                    Assert.True(y == ground + 1 || !site.AboveGround[i] || cells.Contains((x, y - 1, z)),
                        $"cell {x},{y},{z} hangs over the ground at {ground}");
                    rise = Math.Max(rise, y - ground);
                    inWater |= column.WaterLevel[li] > column.Bed[li];
                }
                Assert.False(SurfaceStructureFootprints.Meets(site.MinX, site.MinZ, site.MaxX, site.MaxZ),
                    "a surface structure footprint meets a boulder");
                if (rise >= 6) tall++;
                if (inWater) wet++;
            }
            output.WriteLine($"{sites.Count} clusters, {tall} rising 6+ blocks, {wet} standing in water");
            Assert.True(tall > 0, "some boulders are giants");
        });
    }

    [Fact]
    public void ASiteIsTheSameFromEveryChunkItReaches()
    {
        WithSeed(WorldGenProfile.Dynamic, () =>
        {
            var crossing = 0;
            foreach (var site in Sites(SearchCells, 60))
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
                    // Only a branch's wood above the ground, or a cave's air or a fluid under it, keeps its cell
                    Assert.True(site.AboveGround[i] ? BlockType.IsTreeWood(id) : id == BlockType.Air || BlockType.IsFluid(id),
                        $"cell {site.X[i]},{site.Y[i]},{site.Z[i]} holds {BlockType.ById[id]?.Name} instead of {BlockType.ById[site.Block[i]]?.Name}");
                }
                if (crossing >= 6) break;
            }
            Assert.True(crossing > 0, "some boulders cross a chunk border");
        });
    }

    [Fact]
    public void NoTrunkRootsInOrBesideTheRock()
    {
        WithSeed(WorldGenProfile.Dynamic, () =>
        {
            foreach (var site in Sites(SearchCells, 30))
                for (var x = site.MinX - BoulderConfig.BigBoulderClearance; x <= site.MaxX + BoulderConfig.BigBoulderClearance; x++)
                for (var z = site.MinZ - BoulderConfig.BigBoulderClearance; z <= site.MaxZ + BoulderConfig.BigBoulderClearance; z++)
                {
                    if (!site.Keeps(x, z)) continue;
                    Assert.True(BigBoulders.IsNear(x, z));
                    Assert.False(TreeGenerator.TryGetSite(x, z, out _, out _), $"a tree roots in a boulder at {x},{z}");
                }
        });
    }

    [Fact]
    public void ASiteIsAPureFunctionOfItsCellAndTheSeed()
    {
        WithSeed(WorldGenProfile.Dynamic, () =>
        {
            var first = Sites(SearchCells, 12);
            BigBoulders.ResetCache();
            var second = Sites(SearchCells, 12);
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
