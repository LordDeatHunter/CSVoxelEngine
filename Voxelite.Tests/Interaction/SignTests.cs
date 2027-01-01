using System;
using System.Numerics;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.Signs;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>Signs: a crouched click sets one on a chest's top or side instead of opening the chest, its front facing
/// the player or away from the side it hangs on.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SignTests : IDisposable
{
    private readonly SupportTestWorld _world;
    private readonly BlockType _sign;

    public SignTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        _world = new SupportTestWorld();
        _sign = ContentRegistry.RequireBlock("sign");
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

    private SignManager Signs => _world.World.Stations.Signs;

    // A sign standing on the plateau, and the middle of its board
    private ((int X, int Y, int Z) Cell, Vector3 Board) StandingSign()
    {
        var cell = (X: 6, Y: _world.Top + 1, Z: 6);
        _world.Load(cell.X, cell.Y, cell.Z);
        _world.Set(cell.X, cell.Y, cell.Z, _sign.Id);
        return (cell, new Vector3(cell.X, cell.Y, cell.Z) + _sign.SignFaceAt(0)!.Value);
    }

    [Theory]
    [InlineData(SignAlign.Left)]
    [InlineData(SignAlign.Center)]
    [InlineData(SignAlign.Right)]
    public void AWrittenSignComesBackFromTheSaveAndABadEntryIsDropped(SignAlign align)
    {
        var (cell, board) = StandingSign();
        _world.Player.Aim(board - Vector3.UnitZ * 2f, Vector3.UnitZ);
        Assert.True(Signs.TryWrite(_world.Player.Context, _world.Manager, cell, ["Copper", "and tin"], align));
        var saved = Signs.Capture();
        saved.Add(new StationSaveData.SignData { Lines = ["Nowhere"] });
        var parsed = StationSaveCodec.TryParse(StationSaveCodec.ToBytes(new StationSaveData { Signs = saved }));

        var restored = new SignManager();
        Assert.Equal(1, restored.Restore(parsed!.Signs));
        Assert.Equal(cell, Assert.Single(restored.Texts).Key);
        Assert.Equal(Signs.WritingAt(cell).Lines, restored.WritingAt(cell).Lines);
        Assert.Equal(align, restored.WritingAt(cell).Align);
    }
}
