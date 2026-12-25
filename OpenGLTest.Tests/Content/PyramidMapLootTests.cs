using System;
using System.Collections.Generic;
using VoxelEngine.Content.Loot;
using VoxelEngine.Entities;
using VoxelEngine.Entities.PyramidMobs;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Pyramids;
using Xunit;

namespace VoxelEngine.Tests.Content;

/// <summary>
/// Where the pyramid map comes from: a mummy's loot (its entity's table, the one the cave mob manager rolls where it
/// fell) yields one now and then out on the sand and never inside a pyramid, by the table's <c>outsidePyramid</c> pool,
/// which holds for any table that sets it.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class PyramidMapLootTests : IDisposable
{
    private const int Rolls = 4000;

    public PyramidMapLootTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
    }

    public void Dispose() => WorldSeed.Apply(WorldSeed.Default);

    private static ushort Map => ContentRegistry.RequireItem("pyramid_map").Id;

    private static int MapsRolledAt(int x, int y, int z)
    {
        var table = EntityRegistry.Require(Mummy.EntityName).LootTable!;
        var random = new Random(7);
        var loot = new List<ushort>();
        for (var i = 0; i < Rolls; i++) table.Roll(new LootContext(x, y, z), loot, random);
        return loot.FindAll(id => id == Map).Count;
    }

    [Fact]
    public void AMummyDropsAPyramidMapOnlyOutsideEveryPyramid()
    {
        Assert.True(PyramidPlacement.TryFindNearest(0, 0, PyramidConfig.LocateRings, out var site), "no pyramid near the origin");
        // A cell of its ground floor, inside the bricks, and one out on the sand past everything the site shapes
        var y = site.BaseY + 1;
        var outsideX = site.CenterX + site.Reach + 40;
        Assert.True(PyramidPlacement.TryFindHolding(site.CenterX, y, site.CenterZ, out _));
        Assert.False(PyramidPlacement.TryFindHolding(outsideX, y, site.CenterZ, out _));

        Assert.Equal(0, MapsRolledAt(site.CenterX, y, site.CenterZ));
        Assert.InRange(MapsRolledAt(outsideX, y, site.CenterZ), 1, Rolls / 4);
    }
}
