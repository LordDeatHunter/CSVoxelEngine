using System;
using System.Numerics;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>
/// The torch is a placeable light source that needs the block it stands on: its light spreads
/// from its own cell, and it pops with its loot when that block goes.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class TorchTests : IDisposable
{
    private readonly ushort _torch;
    private readonly ushort _stone;
    private SupportTestWorld? _world;

    public TorchTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        _torch = ContentRegistry.RequireBlock("torch").Id;
        _stone = ContentRegistry.RequireBlock("stone").Id;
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

    [Fact]
    public void BreakingTheBlockUnderATorchPopsIt()
    {
        _world = new SupportTestWorld();
        var (x, z) = (4, 4);
        var ground = _world.Top;
        _world.Load(x, ground, z);

        Assert.True(_world.Place(_torch, new Vector3(x, ground, z), Vector3.UnitY));
        Assert.Equal(_torch, _world.IdAt(x, ground + 1, z));

        // Mining a neighboring ground block leaves it standing
        Assert.True(_world.Break(x + 1, ground, z));
        Assert.Equal(_torch, _world.IdAt(x, ground + 1, z));

        // The block it stands on takes it down
        Assert.True(_world.Break(x, ground, z));
        Assert.Equal(BlockType.Air, _world.IdAt(x, ground + 1, z));
    }
}
