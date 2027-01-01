using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.Player;
using VoxelEngine.VisualTest;
using Xunit;

namespace VoxelEngine.Tests.Player;

public sealed class BlockMovementTests
{
    public BlockMovementTests() => TestContent.EnsureLoaded();

    private const float Dt = 0.05f;
    private const int Frames = 20;

    // One chunk: a stone floor at y=0, plus a body-height field of `fill` from x=4 on
    // (air means no field). The player starts at x=2.5 on the floor facing +X.
    private static ChunkManager Field(ushort fill, out Camera camera)
    {
        var manager = new ChunkManager(null!);
        var chunk = new Chunk(null!, Vector3.Zero, generateBlockData: false);
        chunk.IsBlockDataReady = true;
        var stone = ContentRegistry.RequireBlock("stone").Id;
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
            chunk.SetBlockRaw(x, 0, z, stone, 0);
        if (fill != BlockType.Air)
        {
            for (var x = 4; x < Chunk.Size; x++)
            for (var y = 1; y <= 3; y++)
            for (var z = 0; z < Chunk.Size; z++)
                chunk.SetBlockRaw(x, y, z, fill, 0);
        }
        manager.Chunks[Vector3.Zero] = chunk;

        camera = new Camera(null, null);
        camera.TestTeleport(new Vector3(2.5f, 1f + Camera.EyeHeight, 8.5f), yaw: 0f, pitch: 0f);
        return manager;
    }

    private static void RunForward(Camera camera, ChunkManager manager)
    {
        var keys = new ScriptedKeyboard();
        keys.Press([Key.W]);
        for (var i = 0; i < Frames; i++)
            camera.Update(Dt, keys, manager);
        keys.ReleaseAll();
    }

    [Fact]
    public void StoneStopsTheWalk()
    {
        var manager = Field(ContentRegistry.RequireBlock("stone").Id, out var camera);

        RunForward(camera, manager);

        Assert.True(camera.Position.X < 4f, $"walked through stone to x={camera.Position.X}");
    }
}
