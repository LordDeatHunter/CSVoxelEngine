using System;
using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.Player;
using VoxelEngine.VisualTest;
using Xunit;

namespace VoxelEngine.Tests.Player;

/// <summary>The sink and soft-landing block flags.</summary>
public sealed class SinkBlockTests
{
    public SinkBlockTests() => TestContent.EnsureLoaded();

    private const float Dt = 1f / 60f;

    // The shipped sink block: the solid cloud of the sky's cloud slab
    private static ushort Cloud => ContentRegistry.RequireBlock("cloud_block").Id;

    private static ChunkManager Floor(ushort topId) => MobTestWorld.Floor(topId);

    private static Camera DroppedFrom(float feet)
    {
        var camera = new Camera(null, null);
        camera.TestTeleport(new Vector3(2.5f, feet + Camera.EyeHeight, 8.5f), yaw: 0f, pitch: 0f);
        return camera;
    }

    private static float Feet(Camera camera) => camera.Position.Y - Camera.EyeHeight;

    [Fact]
    public void ASunkBodyJumpsBackOut()
    {
        var manager = Floor(Cloud);
        var camera = DroppedFrom(1f);
        var keys = new ScriptedKeyboard();
        for (var i = 0; i < 300; i++)
            camera.Update(Dt, keys, manager);

        keys.Press([Key.Space]);
        var peak = Feet(camera);
        for (var i = 0; i < 30; i++)
        {
            camera.Update(Dt, keys, manager);
            peak = MathF.Max(peak, Feet(camera));
        }
        Assert.True(peak > 1.5f, $"the jump out of the layer peaked at {peak}");
    }
}
