using System;
using System.Numerics;
using VoxelEngine.Simulation.Aging;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>The way of a cheese through the authoritative world's own right-click and its timer (<c>stageWork</c>,
/// <see cref="VoxelEngine.Interaction.StageWorkInteraction"/>, and <c>aging</c>, <see cref="AgingManager"/>).</summary>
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

    private AgingManager Aging => _world.World.Smithing.Aging;

    // Runs the timers for a share of the cheese's whole time, in small frames
    private void Age(float share, AgingManager? timers = null)
    {
        const int frames = 100;
        for (var i = 0; i < frames; i++)
            (timers ?? Aging).Update(Fresh.Aging!.Seconds * share / frames, _world.Manager,
                (cell, id, state) => _world.World.RandomTicks.Replace(_world.Manager, cell, id, state));
    }

    [Fact]
    public void ASavedCheeseGoesOnFromWhereItWas()
    {
        _world.Set(X, _y, Z, Fresh.Id, 1);
        Age(0.6f);
        var restored = new AgingManager();
        Assert.Equal(0, restored.Restore(Aging.Capture()));
        Age(0.3f, restored);
        Assert.Equal(Fresh.Id, _world.IdAt(X, _y, Z));
        Age(0.15f, restored);
        Assert.Equal(Wheel.Id, _world.IdAt(X, _y, Z));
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
}
