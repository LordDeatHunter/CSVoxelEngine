using System;
using System.Numerics;
using VoxelEngine.Interaction;
using VoxelEngine.Player;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>
/// The crouch bridge through the real right-click and placement path: a crouched click with a block in hand, aimed
/// down at the edge of the block underfoot, fills the empty cell beyond that edge and spends the block; the same
/// click uncrouched never does.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class CrouchBridgePlacementTests : IDisposable
{
    private readonly SupportTestWorld _world;

    public CrouchBridgePlacementTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        _world = new SupportTestWorld();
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

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ACrouchedClickAtTheEdgeUnderfootFillsTheCellBeyondIt(bool sneaking)
    {
        // The player stands on (8, Top, 8); the plateau cell beyond its +X edge is dug out
        var top = _world.Top;
        _world.Load(9, top, 8);
        _world.Set(9, top, 8, BlockType.Air);
        _world.Player.Inventory.Add(_world.Stone, 2);
        Assert.True(_world.Player.Inventory.PickBlock(_world.Stone));
        var eye = new Vector3(8.8f, top + 1 + Camera.EyeHeight, 8.5f);
        _world.Player.Aim(eye, Vector3.Normalize(new Vector3(8.9f, top + 0.999f, 8.5f) - eye));
        _world.Player.Context.RemoteSneaking = sneaking;

        var claimed = _world.World.RightClick.TryUseSelected(World.InteractionReach, _world.Player.Context, out var outcome,
            beginTimedUse: false);

        Assert.Equal(sneaking, _world.IdAt(9, top, 8) == _world.Stone);
        if (!sneaking) return;
        Assert.True(claimed);
        Assert.Equal(RightClickOutcome.Place, outcome);
        Assert.Equal(1, _world.Player.Inventory.CountFor(_world.Stone));
    }
}
