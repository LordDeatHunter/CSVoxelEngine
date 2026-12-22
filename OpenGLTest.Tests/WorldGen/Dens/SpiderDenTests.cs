using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Dens;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Dens;

/// <summary>
/// The spider dens (<see cref="SpiderDenSites"/>, <see cref="SpiderDenStamp"/>): a site is a pure function of its cell
/// and the seed, sealed under its cover and over the barrier; the generated cavern holds nothing but air and its own
/// dressing, with the heart chest on the floor under the center; every crack runs out past the shell as open air, so
/// the den opens into the rock around; and a point inside a den finds it.
/// </summary>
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

    // The generated chunks covering a box of world cells, read through one lookup
    private static Func<int, int, int, ushort> Generate(Vector3 min, Vector3 max)
    {
        var chunks = new Dictionary<Vector3, Chunk>();
        for (var cx = VoxelCoords.WorldToChunk((int)min.X); cx <= VoxelCoords.WorldToChunk((int)max.X); cx++)
        for (var cy = VoxelCoords.WorldToChunk((int)min.Y); cy <= VoxelCoords.WorldToChunk((int)max.Y); cy++)
        for (var cz = VoxelCoords.WorldToChunk((int)min.Z); cz <= VoxelCoords.WorldToChunk((int)max.Z); cz++)
        {
            var chunk = new Chunk(null!, new Vector3(cx, cy, cz), generateBlockData: false);
            ChunkTerrainFill.GenerateBlockData(chunk);
            chunks[new Vector3(cx, cy, cz)] = chunk;
        }
        return (x, y, z) =>
        {
            var chunk = chunks[new Vector3(VoxelCoords.WorldToChunk(x), VoxelCoords.WorldToChunk(y), VoxelCoords.WorldToChunk(z))];
            var (lx, ly, lz) = VoxelCoords.LocalOf(x, y, z);
            return chunk.GetLocalBlock(lx, ly, lz);
        };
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

    [Fact]
    public void TheCavernHoldsOnlyAirAndItsDressingWithTheChestAtItsHeart()
    {
        var site = NearestDen();
        var reach = new Vector3(site.RadiusX * 1.3f + 1, 0, site.RadiusZ * 1.3f + 1);
        var cellAt = Generate(new Vector3(site.CenterX - reach.X, site.FloorY, site.CenterZ - reach.Z),
            new Vector3(site.CenterX + reach.X, site.CenterY + site.RadiusUp * 1.3f + 1, site.CenterZ + reach.Z));
        var allowed = new HashSet<ushort> { BlockType.Air, SpiderDenStamp.Cobweb, SpiderDenStamp.BonePile, SpiderDenStamp.HeartChest,
            SpiderDenStamp.EggSac };
        var counts = new Dictionary<ushort, int>();
        for (var x = (int)(site.CenterX - reach.X); x <= site.CenterX + reach.X; x++)
        for (var z = (int)(site.CenterZ - reach.Z); z <= site.CenterZ + reach.Z; z++)
        for (var y = site.FloorY; y <= site.CenterY + site.RadiusUp * 1.3f; y++)
        {
            if (!site.Holds(x, y, z)) continue;
            var id = cellAt(x, y, z);
            Assert.Contains(id, allowed);
            counts[id] = counts.GetValueOrDefault(id) + 1;
        }

        var (hx, hy, hz) = site.Heart;
        Assert.Equal(SpiderDenStamp.HeartChest, cellAt(hx, hy, hz));
        Assert.Equal(1, counts.GetValueOrDefault(SpiderDenStamp.HeartChest));
        Assert.True(counts.GetValueOrDefault(SpiderDenStamp.Cobweb) > counts.GetValueOrDefault(SpiderDenStamp.BonePile),
            "a den should be webbed more than it is strewn with bones");
        Assert.True(counts.GetValueOrDefault(BlockType.Air) > counts.GetValueOrDefault(SpiderDenStamp.Cobweb),
            "a den should stay mostly open to move through");
    }

    [Fact]
    public void WebsThickenTowardTheWallsAndRoof()
    {
        var site = NearestDen();
        var middle = SpiderDenStamp.WebChance(site, site.CenterX, site.CenterY, site.CenterZ);
        var wallX = site.CenterX + (int)(site.RadiusX * 0.95f);
        Assert.True(SpiderDenStamp.WebChance(site, wallX, site.CenterY, site.CenterZ) > middle);
        var roofY = site.CenterY + (int)(site.RadiusUp * 0.9f);
        Assert.True(SpiderDenStamp.WebChance(site, site.CenterX, roofY, site.CenterZ) > middle);
    }

    [Fact]
    public void EveryCrackRunsOutPastTheShellAsOpenAir()
    {
        var site = NearestDen();
        foreach (var crack in site.Cracks)
        {
            // The last node far enough from the cavern to be past its shell
            var end = crack.Nodes[^1].Center;
            var (x, y, z) = ((int)MathF.Floor(end.X), (int)MathF.Floor(end.Y), (int)MathF.Floor(end.Z));
            Assert.False(site.Holds(x, y, z), "a crack should end outside the cavern");
            var cellAt = Generate(new Vector3(x, y, z), new Vector3(x, y, z));
            // The crack's bore is open there (a worm-style carve keeps the ground margin, so a crack is never
            // forced through the surface, and the dens sit far deeper)
            Assert.Equal(BlockType.Air, cellAt(x, y, z));
        }
    }

    [Fact]
    public void APointInsideADenFindsItAndOneFarFromAnyDoesNot()
    {
        var site = NearestDen();
        Assert.True(SpiderDenSites.TryFindAt(site.Center, out var found));
        Assert.Equal((site.CellX, site.CellZ), (found.CellX, found.CellZ));
        Assert.False(SpiderDenSites.TryFindAt(site.Center + new Vector3(0, 60, 0), out _));
    }
}
