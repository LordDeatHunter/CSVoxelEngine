using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content;
using VoxelEngine.Content.Blocks;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Uplands;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.WorldGen.Uplands;

/// <summary>
/// Earth pillars (<see cref="EarthPillars"/>, <see cref="EarthPillarStamp"/>): Dynamic-only spires on temperate
/// (forest or snowless taiga) ground that taper to a single point, are dirt with stone strata and grass on top of every column, keep trees off
/// their narrow upper ledges, and now and then hide a sealed loot chest under cobwebs in an alcove at their foot.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class EarthPillarTests(ITestOutputHelper output)
{
    private const int SearchCells = 160;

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

    // The accepted pillars in a square of cells round the origin, nearest first
    private static List<PillarSite> Sites(int cells, int max = int.MaxValue)
    {
        var sites = new List<PillarSite>();
        for (var ring = 0; ring <= cells && sites.Count < max; ring++)
        for (var gx = -ring; gx <= ring; gx++)
        for (var gz = -ring; gz <= ring; gz++)
        {
            if (Math.Max(Math.Abs(gx), Math.Abs(gz)) != ring) continue;
            var site = EarthPillars.SiteAt(gx, gz);
            if (site.Exists) sites.Add(site);
        }
        return sites;
    }

    private static int HeightAt(int x, int z) =>
        ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift)
            .Heights[((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask)];

    private static Chunk Generate(int x, int y, int z)
    {
        var chunk = new Chunk(null!, new Vector3(x >> Chunk.SizeShift, y >> Chunk.SizeShift, z >> Chunk.SizeShift),
            generateBlockData: false);
        ChunkTerrainFill.GenerateBlockData(chunk);
        return chunk;
    }

    [Fact]
    public void ALegacyWorldHasNoPillars()
    {
        WithSeed(WorldGenProfile.Legacy, () =>
        {
            for (var x = -3000; x <= 3000; x += 37)
            for (var z = -3000; z <= 3000; z += 41)
                Assert.Equal(int.MinValue, EarthPillars.TopAt(x, z));
        });
    }

    [Fact]
    public void PillarsStandOnDrySnowlessGroundAndRiseToASinglePoint()
    {
        WithSeed(WorldGenProfile.Dynamic, () =>
        {
            var sites = Sites(SearchCells, 12);
            Assert.NotEmpty(sites);
            foreach (var site in sites)
            {
                output.WriteLine($"pillar at {site.CenterX},{site.BaseY},{site.CenterZ} height {site.Height} radius {site.Radius:0.0} alcove {site.RollsAlcove}");
                Assert.True(TerrainGenerator.BiomeAt(site.CenterX, site.CenterZ) is Biome.Forest or Biome.Taiga);
                Assert.True(TerrainGenerator.ColdWeight(site.CenterX, site.CenterZ) < WorldGenerationConfig.SnowColdThreshold,
                    "no pillar stands in the snow");
                Assert.False(TerrainGenerator.IsWaterColumn(site.CenterX, site.CenterZ, site.BaseY));
                Assert.True(site.Top < WorldGenerationConfig.DynamicMountainRockHeight, "the spire stays under the rock line");

                // Count the columns reaching the ground and the top: the point is one column on a wider base
                var reach = EarthPillars.Reach;
                var (atBase, atTop) = (0, 0);
                for (var dx = -reach; dx <= reach; dx++)
                for (var dz = -reach; dz <= reach; dz++)
                {
                    var top = site.TopAt(site.CenterX + dx, site.CenterZ + dz);
                    if (top == int.MinValue) continue;
                    atBase++;
                    if (top == site.Top) atTop++;
                }
                Assert.Equal(1, atTop);
                Assert.True(atBase >= 5, "the base is several columns wide");

                // The heightmap carries the spire: its point column stands at least at the pillar's top
                var pointHeight = int.MinValue;
                for (var dx = -reach; dx <= reach; dx++)
                for (var dz = -reach; dz <= reach; dz++)
                    if (site.TopAt(site.CenterX + dx, site.CenterZ + dz) == site.Top)
                        pointHeight = HeightAt(site.CenterX + dx, site.CenterZ + dz);
                Assert.True(pointHeight >= site.Top);
            }
        });
    }

    [Fact]
    public void APillarIsDirtWithStoneStrataUnderGrass()
    {
        WithSeed(WorldGenProfile.Dynamic, () =>
        {
            var site = Sites(SearchCells).Find(s => s.Height >= 16);
            Assert.True(site.Exists, "a tall pillar exists near the origin");
            var x = site.CenterX;
            var z = site.CenterZ;
            for (var dx = -1; dx <= 1 && HeightAt(x, z) < site.Top; dx++)
            for (var dz = -1; dz <= 1; dz++)
                if (site.TopAt(site.CenterX + dx, site.CenterZ + dz) == site.Top) (x, z) = (site.CenterX + dx, site.CenterZ + dz);

            var grass = ContentRegistry.RequireBlock("grass").Id;
            var kinds = new HashSet<ushort>();
            for (var y = site.BaseY + 1; y <= site.Top; y++)
            {
                var chunk = Generate(x, y, z);
                var id = chunk.GetLocalBlock(x & Chunk.SizeMask, y & Chunk.SizeMask, z & Chunk.SizeMask);
                if (y == site.Top) Assert.Equal(grass, id);
                else kinds.Add(id);
            }
            Assert.Contains(TerrainGenerator.SoilBlock, kinds);
            Assert.Contains(TerrainGenerator.RockBlock, kinds);
        });
    }

    [Fact]
    public void NoTreeRootsOnAPillarsUpperLedges()
    {
        WithSeed(WorldGenProfile.Dynamic, () =>
        {
            foreach (var site in Sites(SearchCells, 40))
            {
                var reach = EarthPillars.Reach;
                for (var dx = -reach; dx <= reach; dx++)
                for (var dz = -reach; dz <= reach; dz++)
                {
                    var x = site.CenterX + dx;
                    var z = site.CenterZ + dz;
                    var top = site.TopAt(x, z);
                    if (top < site.BaseY + 3 || HeightAt(x, z) != top) continue;
                    Assert.False(TreeGenerator.TryGetSite(x, z, out _, out _),
                        $"a tree roots on the pillar ledge at {x},{top},{z}");
                }
            }
        });
    }

    [Fact]
    public void AnAlcoveHoldsASealedChestUnderCobwebs()
    {
        WithSeed(WorldGenProfile.Dynamic, () =>
        {
            EarthPillarStamp.Alcove alcove = default;
            var found = false;
            foreach (var site in Sites(SearchCells))
            {
                if (!EarthPillarStamp.TryPlanAlcove(site, out alcove)) continue;
                found = true;
                output.WriteLine($"alcove of {site.CenterX},{site.BaseY},{site.CenterZ}: chest {alcove.InnerX},{alcove.FloorY + 1},{alcove.InnerZ}");
                break;
            }
            Assert.True(found, "an alcove exists near the origin");

            var y = alcove.FloorY + 1;
            var chest = Generate(alcove.InnerX, y, alcove.InnerZ);
            int Lx(int x) => x & Chunk.SizeMask;
            var chestId = ContentRegistry.RequireBlock("pillar_chest").Id;
            Assert.Equal(chestId, chest.GetLocalBlock(Lx(alcove.InnerX), Lx(y), Lx(alcove.InnerZ)));
            var state = chest.GetLocalState(Lx(alcove.InnerX), Lx(y), Lx(alcove.InnerZ));
            Assert.NotEqual(0, state & ChestProfile.SealedBit);
            Assert.True(BlockType.ById[chestId]!.Chest!.HasLoot, "the chest rolls a loot table");

            var above = Generate(alcove.InnerX, y + 1, alcove.InnerZ);
            Assert.Equal(ContentRegistry.RequireBlock("cobweb").Id,
                above.GetLocalBlock(Lx(alcove.InnerX), Lx(y + 1), Lx(alcove.InnerZ)));

            // The chest faces out of the alcove: one step along its facing leaves the hollow for open ground
            var (fx, fz) = (state & 3) switch { 0 => (0, -1), 1 => (0, 1), 2 => (-1, 0), _ => (1, 0) };
            var stepX = alcove.InnerX + fx;
            var stepZ = alcove.InnerZ + fz;
            if (stepX == alcove.OuterX && stepZ == alcove.OuterZ) (stepX, stepZ) = (stepX + fx, stepZ + fz);
            Assert.True(HeightAt(stepX, stepZ) <= alcove.FloorY + 1, "the alcove opens onto the ground outside");
        });
    }
}
