using System;
using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.Player;
using VoxelEngine.VisualTest;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>The rope and the block flags behind it.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class RopeTests : IDisposable
{
    private const float Dt = 0.05f;

    public RopeTests()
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

    private static ushort Rope => ContentRegistry.RequireBlock("rope").Id;

    // One chunk: a stone floor at y=0 and a rope hanging in the column (8, 8) from y=2 up to the given top
    private static ChunkManager RopeColumn(int top, out Camera camera, Vector3 eye)
    {
        var manager = new ChunkManager(null!);
        var chunk = new Chunk(null!, Vector3.Zero, generateBlockData: false) { IsBlockDataReady = true };
        var stone = ContentRegistry.RequireBlock("stone").Id;
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
            chunk.SetBlockRaw(x, 0, z, stone, 0);
        for (var y = 2; y <= top; y++)
            chunk.SetBlockRaw(8, y, 8, Rope, 0);
        manager.Chunks[Vector3.Zero] = chunk;
        camera = new Camera(null, null);
        camera.TestTeleport(eye, yaw: 0f, pitch: 0f);
        return manager;
    }

    private static float Run(Camera camera, ChunkManager manager, int frames, params Key[] held)
    {
        var keys = new ScriptedKeyboard();
        keys.Press(held);
        for (var i = 0; i < frames; i++)
            camera.Update(Dt, keys, manager);
        return camera.Position.Y;
    }

    [Fact]
    public void ABodyOnARopeHangsClimbsAndDescends()
    {
        var start = new Vector3(8.5f, 10f + Camera.EyeHeight, 8.5f);
        var manager = RopeColumn(24, out var camera, start);

        Assert.Equal(start.Y, Run(camera, manager, 20), 3);
        var climbed = Run(camera, manager, 20, Key.Space);
        Assert.True(climbed > start.Y + 1f, $"Space should climb: {climbed}");
        Assert.True(Run(camera, manager, 20, Key.ControlLeft) < climbed - 1f, "crouch should descend");
    }
}
