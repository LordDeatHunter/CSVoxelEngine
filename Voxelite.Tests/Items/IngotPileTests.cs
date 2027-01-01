using System.Numerics;
using VoxelEngine.Items;
using VoxelEngine.Simulation.Ingots;
using Xunit;

namespace VoxelEngine.Tests.Items;

/// <summary>
/// Ingot piles (<see cref="PlaceIngotItem"/>, <see cref="IngotPileManager"/>): every ingot item lays onto the same
/// pile in the order it was placed, a full pile takes no more, and the layout alternates direction per layer.
/// </summary>
public sealed class IngotPileTests
{
    public IngotPileTests() => TestContent.EnsureLoaded();

    private static ushort Pile => ContentRegistry.RequireBlock("ingot_pile").Id;

    private static StubItemUseWorld PileWorld()
    {
        var world = new StubItemUseWorld { RaycastHits = true, RaycastHit = new Vector3(2, 3, 4), RaycastNormal = Vector3.UnitY };
        world.Cells[(2, 3, 4)] = (Pile, 0);
        return world;
    }

    private static Item Ingot(string name) => ContentRegistry.RequireItem(name);

    [Fact]
    public void MixedMetalsStackInPlacingOrderAndEachSpendsOneUnit()
    {
        var world = PileWorld();
        var copper = Ingot("copper_ingot");
        var tin = Ingot("tin_ingot");
        Assert.True(copper.OnUse(new ItemUseContext(world, 5f, 0), null).Applied);
        Assert.True(tin.OnUse(new ItemUseContext(world, 5f, 0), null).Applied);
        Assert.Equal([copper.Id, tin.Id], world.Ingots[(2, 3, 4)]);
        Assert.Equal(2, world.Consumed);
    }

    [Fact]
    public void AGeneratedPileFillsNearAPlayerOnceTakesAnyIngotAndStaysGoneOnceEmptied()
    {
        var (manager, center) = MeshTestWorld.WalledArea(MeshTestWorld.HighAbove);
        MeshTestWorld.FillWalledArea(manager, ContentRegistry.RequireBlock("stone").Id);
        foreach (var chunk in manager.Chunks.Values) chunk.IsBlockDataReady = true;
        var copper = Ingot("copper_ingot");
        var origin = center.Position * Chunk.Size;
        var (x, y, z) = ((int)origin.X + 5, (int)origin.Y + 6, (int)origin.Z + 7);
        center.SetBlockRaw(5, 6, 7, copper.IngotBlockId, 0);
        var piles = new IngotPileManager();
        var generated = new GeneratedIngotPiles();
        void Scan(Vector3 eye) =>
            generated.Update(IngotPileConfig.GeneratedScanSeconds, manager, piles, [new StubTarget(eye)]);

        Scan(origin + new Vector3(1000f, 0f, 0f));
        Assert.Equal(0, piles.CountAt(x, y, z));

        Scan(origin);
        var laid = piles.CountAt(x, y, z);
        Assert.InRange(laid, 1, IngotPileConfig.Capacity);
        Assert.All(piles.IngotsAt(x, y, z)!, id => Assert.Equal(copper.Id, id));

        // What the player does to it stays: a taken ingot is not laid back
        Assert.True(piles.TryTakeLast(x, y, z, out _));
        Scan(origin);
        Assert.Equal(laid - 1, piles.CountAt(x, y, z));

        // It is a pile like any other, so a held ingot of another metal lies down on it
        var world = PileWorld();
        world.Cells[(2, 3, 4)] = (copper.IngotBlockId, 0);
        var tin = Ingot("tin_ingot");
        Assert.True(tin.OnUse(new ItemUseContext(world, 5f, 0), null).Applied);
        Assert.Equal([tin.Id], world.Ingots[(2, 3, 4)]);

        // Emptied, its block goes with the last ingot and nothing comes back
        center.SetBlockRaw(5, 6, 7, BlockType.Air, 0);
        piles.NotifyBlockRemoved(x, y, z, null);
        Scan(origin);
        Assert.Equal(0, piles.CountAt(x, y, z));
    }

    [Fact]
    public void AFullPileTakesNoMoreIngots()
    {
        var world = PileWorld();
        var copper = Ingot("copper_ingot");
        for (var i = 0; i < IngotPileConfig.Capacity; i++)
            Assert.True(copper.OnUse(new ItemUseContext(world, 5f, 0), null).Applied);
        var consumed = world.Consumed;
        Assert.False(copper.OnUse(new ItemUseContext(world, 5f, 0), null).Applied);
        Assert.Equal(IngotPileConfig.Capacity, world.Ingots[(2, 3, 4)].Count);
        Assert.Equal(consumed, world.Consumed);
    }
}
