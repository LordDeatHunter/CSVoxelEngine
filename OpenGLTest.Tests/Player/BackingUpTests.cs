using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.Player;
using VoxelEngine.VisualTest;
using Xunit;

namespace VoxelEngine.Tests.Player;

/// <summary>Backing up on foot is as slow as a crouched walk, and a crouched body backing up is slower than either.</summary>
public sealed class BackingUpTests
{
    private const float Dt = 0.05f;

    public BackingUpTests() => TestContent.EnsureLoaded();

    [Fact]
    public void BackingUpIsAsSlowAsACrouchAndTheTwoStack()
    {
        var walk = Pace(Key.W);
        var crouched = Pace(Key.W, Key.ControlLeft);
        var backing = Pace(Key.S);
        var both = Pace(Key.S, Key.ControlLeft);

        Assert.True(crouched < walk);
        Assert.Equal(crouched, backing, 2);
        Assert.Equal(crouched * backing / walk, both, 2);
    }

    /// <summary>The settled speed on a stone floor with <paramref name="held"/> down, blocks per second.</summary>
    private static float Pace(params Key[] held)
    {
        var manager = Floor();
        var camera = new Camera(null, null);
        camera.TestTeleport(new Vector3(8f, 5f + Camera.EyeHeight, 8f), yaw: 0f, pitch: 0f);
        for (var i = 0; i < 10; i++) camera.Update(Dt, new ScriptedKeyboard(), manager);
        var keys = new ScriptedKeyboard();
        keys.Press(held);
        for (var i = 0; i < 12; i++) camera.Update(Dt, keys, manager);
        var from = camera.Position;
        camera.Update(Dt, keys, manager);
        return (camera.Position - from).Length() / Dt;
    }

    private static ChunkManager Floor()
    {
        var manager = new ChunkManager(null!);
        var stone = ContentRegistry.RequireBlock("stone").Id;
        for (var cx = -1; cx <= 1; cx++)
        {
            var corner = new Vector3(cx, 0f, 0f);
            var chunk = new Chunk(null!, corner, generateBlockData: false) { IsBlockDataReady = true };
            for (var x = 0; x < Chunk.Size; x++)
            for (var z = 0; z < Chunk.Size; z++)
                chunk.SetBlockRaw(x, 4, z, stone, 0);
            manager.Chunks[corner] = chunk;
        }
        return manager;
    }
}
