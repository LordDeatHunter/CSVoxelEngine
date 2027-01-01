using System;
using System.Numerics;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>Cutting a cheese through the authoritative world's own right-click (<c>stageWork</c>,
/// <see cref="VoxelEngine.Interaction.StageWorkInteraction"/>).</summary>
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

    private int Wedges(ushort id) => _world.Player.Inventory.CountFor(id) + _world.World.Drops.CountOf(id);

    private void Hold(ushort id, int count = 1)
    {
        Assert.True(_world.Player.Inventory.Add(id, count));
        Assert.True(_world.Player.Inventory.PickBlock(id));
    }

    // Aimed at the quarter of the cheese that is cut last
    private bool Click()
    {
        var player = _world.Player;
        var target = new Vector3(X + 0.35f, _y + 0.35f, Z + 0.65f);
        player.Aim(player.Context.Eye, Vector3.Normalize(target - player.Context.Eye));
        return _world.World.RightClick.TryUseSelected(World.InteractionReach, player.Context, out _);
    }

    [Theory]
    [InlineData("cheese_wheel")]
    [InlineData("fresh_cheese")]
    public void ACheeseGivesTheSameWedgesCutToTheEndOrBrokenHalfWay(string name)
    {
        var cheese = ContentRegistry.RequireBlock(name);
        var wedge = cheese.StageWork!.GivesId;
        Hold(ContentRegistry.RequireItem("flint_knife").Id);
        _world.Set(X, _y, Z, cheese.Id);
        var cuts = 0;
        while (_world.IdAt(X, _y, Z) == cheese.Id && cuts < 20)
        {
            Assert.True(Click());
            cuts++;
            Assert.Equal(cuts, Wedges(wedge));
        }
        Assert.Equal(0, _world.IdAt(X, _y, Z));
        Assert.Equal(cheese.StageCount, cuts);

        _world.Set(X, _y, Z, cheese.Id);
        Assert.True(Click());
        Assert.True(Click());
        _world.World.Edits.RemoveBlock(new Vector3(X, _y, Z), _world.Player.Context);
        Assert.Equal(2 * cuts, Wedges(wedge));
    }
}
