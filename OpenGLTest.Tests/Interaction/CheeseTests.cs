using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Simulation.RandomTicks;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>
/// The way of a cheese through the authoritative world's own right-click and random ticks (<c>stageWork</c>,
/// <see cref="VoxelEngine.Interaction.StageWorkInteraction"/>, and the <c>age</c> tick): unsalted it never ages, one pinch
/// of salt starts it, it ripens into a wheel by itself, and a wheel gives the same wedges whether it is cut to the end or
/// broken half way.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class CheeseTests : IDisposable
{
    private const int X = 10, Z = 8;
    private readonly SupportTestWorld _world;
    private readonly int _y;

    public CheeseTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        _world = new SupportTestWorld();
        _y = _world.Top + 1;
        _world.Load(X, _y, Z);
    }

    public void Dispose()
    {
        _world.Dispose();
        try
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
        catch (InvalidOperationException)
        {
        }
    }

    private static BlockType Fresh => ContentRegistry.RequireBlock("fresh_cheese");
    private static BlockType Wheel => ContentRegistry.RequireBlock("cheese_wheel");
    private static ushort Wedge => Wheel.StageWork!.GivesId;

    private byte State => _world.Manager.GetStateGlobal(X, _y, Z);
    private int Wedges => _world.Player.Inventory.CountFor(Wedge) + _world.World.Drops.CountOf(Wedge);

    private void Hold(ushort id, int count = 1)
    {
        Assert.True(_world.Player.Inventory.Add(id, count));
        Assert.True(_world.Player.Inventory.PickBlock(id));
    }

    // Aimed at the quarter of the wheel that is cut last
    private bool Click()
    {
        var player = _world.Player;
        var target = new Vector3(X + 0.35f, _y + 0.35f, Z + 0.65f);
        player.Aim(player.Context.Eye, Vector3.Normalize(target - player.Context.Eye));
        return _world.World.TryUseSelected(World.InteractionReach, player.Context, out _);
    }

    private void Tick() => _world.World.RandomTicks.ForceTick(_world.Manager, X, _y, Z);

    [Fact]
    public void OnlyASaltedCheeseRipensAndItTakesSaltOnce()
    {
        _world.Set(X, _y, Z, Fresh.Id);
        for (var i = 0; i < 20; i++) Tick();
        Assert.Equal(Fresh.Id, _world.IdAt(X, _y, Z));
        Assert.Equal(0, State);

        var salt = Fresh.StageWork!.ItemId;
        Hold(salt, 2);
        Assert.True(Click());
        Assert.Equal(1, State);
        Assert.Equal(1, _world.Player.Inventory.CountFor(salt));
        Click();
        Assert.Equal(1, State);
        Assert.Equal(1, _world.Player.Inventory.CountFor(salt));

        for (var i = 0; i < Fresh.StageCount; i++) Tick();
        Assert.Equal(Wheel.Id, _world.IdAt(X, _y, Z));
        Assert.Equal(0, State);
    }

    [Fact]
    public void AWheelGivesTheSameWedgesCutToTheEndOrBrokenHalfWay()
    {
        Hold(ContentRegistry.RequireItem("flint_knife").Id);
        _world.Set(X, _y, Z, Wheel.Id);
        var cuts = 0;
        while (_world.IdAt(X, _y, Z) == Wheel.Id && cuts < 20)
        {
            Assert.True(Click());
            cuts++;
            Assert.Equal(cuts, Wedges);
        }
        Assert.Equal(0, _world.IdAt(X, _y, Z));
        Assert.Equal(Wheel.StageCount, cuts);

        _world.Set(X, _y, Z, Wheel.Id);
        Assert.True(Click());
        Assert.True(Click());
        _world.World.Edits.RemoveBlock(new Vector3(X, _y, Z), _world.Player.Context);
        Assert.Equal(2 * cuts, Wedges);
    }

    [Fact]
    public void ABareHandCutsNothing()
    {
        _world.Set(X, _y, Z, Wheel.Id);
        Click();
        Assert.Equal(0, State);
        Assert.Equal(0, Wedges);
    }
}
