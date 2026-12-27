using System;
using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.VisualTest;
using Xunit;

namespace VoxelEngine.Tests.Player;

/// <summary>The water depth states' movement (<see cref="PlayerPhysics"/> over <see cref="WaterImmersion"/>).</summary>
public sealed class WaterFloatTests
{
    public WaterFloatTests() => TestContent.EnsureLoaded();

    private const float Dt = 1f / 60f;
    // MobTestWorld.Pool(12): the surface 8/9 into the y = 12 cell
    private const float DeepSurface = 12f + FluidState.SourceHeight;

    // Facing +X; a walk starts near the -X edge so it stays inside the one loaded chunk
    private static Camera BodyAt(float feetY, float x = 8.5f)
    {
        var camera = new Camera(null, null);
        camera.TestTeleport(new Vector3(x, feetY + Camera.EyeHeight, 8.5f), yaw: 0f, pitch: 0f);
        return camera;
    }

    private static float Feet(Camera camera) => camera.Position.Y - Camera.EyeHeight;

    private static void Run(Camera camera, ChunkManager chunks, ScriptedKeyboard keys, float seconds,
        Action<Camera>? eachFrame = null)
    {
        for (var t = 0f; t < seconds; t += Dt)
        {
            camera.Update(Dt, keys, chunks);
            eachFrame?.Invoke(camera);
        }
    }

    // The feet height at which WaterFloatRestShare of the body is under the deep pool's surface
    private static float RestFeet => DeepSurface - PlayerConfig.WaterFloatRestShare * PlayerPhysics.PlayerHeight;

    [Fact]
    public void ABodyInDeepWaterComesToRestFloatingAndNeverWades()
    {
        var pool = MobTestWorld.Pool(12);
        // The eye just out of the water, the rest of the body under
        var camera = BodyAt(DeepSurface - Camera.EyeHeight + 0.05f);
        Run(camera, pool, new ScriptedKeyboard(), 6f,
            c => Assert.True(c.WaterPhase >= WaterPhase.Float, $"{c.WaterPhase} at feet {Feet(c)}"));

        Assert.Equal(WaterPhase.Float, camera.WaterPhase);
        Assert.InRange(Feet(camera), RestFeet - 0.05f, RestFeet + 0.05f);
        Assert.InRange(camera.VerticalVelocity, -0.05f, 0.05f);
        Assert.False(camera.IsEyeInWater);
        Assert.True(camera.IsInWater);
    }

    [Fact]
    public void HoldingSpaceAndForwardClimbsOntoAOneDeepLedgeFromTwoDeepWaterAtOnce()
    {
        // Two-deep water for x < 10, then a ledge one block higher with one-deep water on it
        var world = MobTestWorld.Pool(2);
        var ledge = ContentRegistry.RequireBlock("stone").Id;
        for (var x = 10; x < Chunk.Size; x++)
            for (var z = 0; z < Chunk.Size; z++)
                world.Chunks[Vector3.Zero].SetBlockRaw(x, 1, z, ledge, 0);
        var camera = BodyAt(1f, x: 7.5f);
        var keys = new ScriptedKeyboard();
        keys.Press([Key.W, Key.Space]);
        Run(camera, world, keys, 2.5f);

        Assert.Equal(0, camera.SwimStrokeCount);
        Assert.True(camera.Position.X > 10.2f, $"still at x {camera.Position.X}");
    }
}
