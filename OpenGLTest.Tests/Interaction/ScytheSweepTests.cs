using System;
using System.Numerics;
using VoxelEngine.Interaction;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>
/// The scythe's sweep (<see cref="ScytheSweep"/>, <see cref="World.SweepAfterBreak"/>): breaking grass with it cuts the
/// grass around within its radius and nothing else, no other item sweeps, and breaking something outside its tag
/// sweeps nothing.
/// </summary>
[Collection("Worldgen seed")]
public sealed class ScytheSweepTests : IDisposable
{
    private SupportTestWorld? _world;

    public ScytheSweepTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
    }

    public void Dispose()
    {
        _world?.Dispose();
        try
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
        catch (InvalidOperationException)
        {
        }
    }

    private static ushort Block(string name) => ContentRegistry.RequireBlock(name).Id;

    // A plateau patch with a plant on every cell of a square around (cx, cz), returning the grass's y
    private int Meadow(int cx, int cz, int half, ushort plant)
    {
        _world = new SupportTestWorld();
        var ground = _world.Top;
        _world.Load(cx, ground, cz);
        for (var x = cx - half; x <= cx + half; x++)
        for (var z = cz - half; z <= cz + half; z++)
        {
            _world.Set(x, ground, z, Block("dirt"));
            _world.Set(x, ground + 1, z, plant);
        }
        return ground + 1;
    }

    private void Hold(string item)
    {
        var id = ContentRegistry.RequireItem(item).Id;
        Assert.True(_world!.Player.Inventory.Add(id));
        for (var slot = 0; slot < VoxelEngine.UI.InventoryPanel.Inventory.SlotCount && _world.Player.Inventory.SelectedBlockId != id; slot++)
            _world.Player.Inventory.Select(slot);
        Assert.Equal(id, _world.Player.Inventory.SelectedBlockId);
    }

    [Fact]
    public void AScytheCutsTheGrassWithinItsSweepAndNoFurther()
    {
        var grass = Block("tall_grass");
        var radius = ContentRegistry.RequireItem("copper_scythe").Sweep!.Radius;
        var (cx, cz) = (8, 8);
        var y = Meadow(cx, cz, radius + 1, grass);
        // A flower inside the sweep is not grass
        var flower = Block("flower");
        _world!.Set(cx + 1, y, cz, flower);
        Hold("copper_scythe");

        Assert.True(_world.World.BreakBlockFor(_world.Player.Context, new Vector3(cx, y, cz)));
        for (var dx = -radius - 1; dx <= radius + 1; dx++)
        for (var dz = -radius - 1; dz <= radius + 1; dz++)
        {
            var inside = Math.Abs(dx) <= radius && Math.Abs(dz) <= radius;
            var id = _world.IdAt(cx + dx, y, cz + dz);
            if (dx == 1 && dz == 0) Assert.Equal(flower, id);
            else if (inside) Assert.NotEqual(grass, id);
            else Assert.Equal(grass, id);
        }
    }

    [Fact]
    public void OnlyASweepingItemOnItsOwnTagSweeps()
    {
        var grass = Block("tall_grass");
        var (cx, cz) = (8, 8);
        var y = Meadow(cx, cz, 1, grass);

        // A knife breaks one stalk
        Hold("flint_knife");
        Assert.True(_world!.World.BreakBlockFor(_world.Player.Context, new Vector3(cx, y, cz)));
        Assert.Equal(grass, _world.IdAt(cx + 1, y, cz));

        // A scythe breaking a flower beside the grass leaves the grass
        _world.Set(cx, y, cz, Block("flower"));
        Hold("copper_scythe");
        Assert.True(_world.World.BreakBlockFor(_world.Player.Context, new Vector3(cx, y, cz)));
        Assert.Equal(grass, _world.IdAt(cx + 1, y, cz));
    }

    [Fact]
    public void Scythe_Mines_Only_Its_Sweep_Tag()
    {
        TestContent.EnsureLoaded();
        var scythe = ContentRegistry.RequireItem("iron_scythe");
        Assert.True(Mining.CanMine(Block("grass"), scythe));
        Assert.True(Mining.CanMine(Block("bush"), scythe));
        Assert.False(Mining.CanMine(Block("dirt"), scythe));
        Assert.False(Mining.CanMine(Block("stone"), scythe));
    }
}
