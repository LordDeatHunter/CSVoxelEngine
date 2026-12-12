using System;
using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Player;
using VoxelEngine.VisualTest;
using Xunit;

namespace VoxelEngine.Tests.Player;

/// <summary>
/// The crouch edge slowdown: a crouched body on the ground slows as its footing toward its move runs out, the more
/// the closer it is to tipping, never on flat ground or along an edge, and still tips off if it keeps pushing; an
/// uncrouched body and a jump are never slowed.
/// </summary>
public sealed class CrouchEdgeTests
{
    public CrouchEdgeTests() => TestContent.EnsureLoaded();

    private const float Dt = 0.05f;

    // The ledge's top cells are at y = 4, so a body standing on it has its feet at 5
    private const float FeetY = 5f;

    /// <summary>A floor of stone at y = 4 covering x &lt; 8 (and z &lt; <paramref name="zEdge"/>), air beyond.</summary>
    private static ChunkManager Ledge(int dropBelow = 0, int zEdge = Chunk.Size)
    {
        var manager = new ChunkManager(null!);
        var chunk = new Chunk(null!, Vector3.Zero, generateBlockData: false);
        chunk.IsBlockDataReady = true;
        var stone = ContentRegistry.RequireBlock("stone").Id;
        for (var x = 0; x < 8; x++)
        for (var z = 0; z < zEdge; z++)
            chunk.SetBlockRaw(x, 4, z, stone, 0);
        // Optionally a lower floor beyond the edge, a step down
        if (dropBelow > 0)
            for (var x = 8; x < Chunk.Size; x++)
            for (var z = 0; z < Chunk.Size; z++)
                chunk.SetBlockRaw(x, 4 - dropBelow, z, stone, 0);
        manager.Chunks[Vector3.Zero] = chunk;
        return manager;
    }

    private static Vector3 Eye(float x, float z) => new(x, FeetY + Camera.EyeHeight, z);

    private static Camera Standing(ChunkManager manager, float x, float z)
    {
        var camera = new Camera(null, null);
        // Yaw 0 looks along +X
        camera.TestTeleport(Eye(x, z), yaw: 0f, pitch: 0f);
        Run(camera, manager, new ScriptedKeyboard(), 10);
        return camera;
    }

    private static void Run(Camera camera, ChunkManager manager, ScriptedKeyboard keys, int frames)
    {
        for (var i = 0; i < frames; i++)
            camera.Update(Dt, keys, manager);
    }

    private static ScriptedKeyboard Held(params Key[] held)
    {
        var keys = new ScriptedKeyboard();
        keys.Press(held);
        return keys;
    }

    [Fact]
    public void TheSpeedCurveIsFullAwayFromTheEdgeNonDecreasingInTheMarginAndNeverZero()
    {
        const float start = 0.5f, full = 0.1f, min = 0.1f;
        Assert.Equal(1f, MathUtils.CrouchEdgeSpeed(start, start, full, min));
        Assert.Equal(1f, MathUtils.CrouchEdgeSpeed(3f, start, full, min));
        Assert.True(MathUtils.CrouchEdgeSpeed(0f, start, full, min) > 0f);
        var previous = 0f;
        for (var m = 0f; m <= 1f; m += 0.01f)
        {
            var factor = MathUtils.CrouchEdgeSpeed(m, start, full, min);
            Assert.True(factor >= previous, $"the factor fell from {previous} to {factor} at margin {m}");
            previous = factor;
        }
    }

    [Fact]
    public void FlatGroundIsNeverSlowed()
    {
        var manager = Ledge();
        for (var dir = -1f; dir <= 1f; dir += 2f)
        {
            Assert.Equal(1f, CrouchEdge.SpeedFactor(Eye(3.5f, 8.5f), 0, dir * 0.05f, manager));
            Assert.Equal(1f, CrouchEdge.SpeedFactor(Eye(3.5f, 8.5f), 2, dir * 0.05f, manager));
        }
    }

    [Fact]
    public void TheSlowdownGrowsSteadilyTowardTheEdge()
    {
        var manager = Ledge();
        var previous = 1f;
        var strongest = 1f;
        // The edge is at x = 8 and the footprint leaves it once the center is a radius past it
        for (var x = 7f; x < 8f + PlayerPhysics.PlayerRadius - 0.005f; x += 0.01f)
        {
            var factor = CrouchEdge.SpeedFactor(Eye(x, 8.5f), 0, 0.05f, manager);
            Assert.True(factor <= previous + 1e-4f, $"the slowdown eased off from {previous} to {factor} at x = {x}");
            Assert.True(factor > 0f, "a crouched body must still be able to push on");
            previous = factor;
            strongest = MathF.Min(strongest, factor);
        }
        Assert.True(strongest < 0.5f, "the tipping point barely slows the body");
        // Backing away from the edge is never slowed
        Assert.Equal(1f, CrouchEdge.SpeedFactor(Eye(8.2f, 8.5f), 0, -0.05f, manager));
    }

    [Fact]
    public void WalkingAlongAnEdgeIsNotSlowedButAnOuterCornerSlowsBothWays()
    {
        var manager = Ledge();
        // Leaning out over the edge: along it, either way, is full speed
        Assert.Equal(1f, CrouchEdge.SpeedFactor(Eye(8.2f, 8.5f), 2, 0.05f, manager));
        Assert.Equal(1f, CrouchEdge.SpeedFactor(Eye(8.2f, 8.5f), 2, -0.05f, manager));

        var corner = Ledge(zEdge: 8);
        Assert.True(CrouchEdge.SpeedFactor(Eye(8.1f, 8.1f), 0, 0.05f, corner) < 1f);
        Assert.True(CrouchEdge.SpeedFactor(Eye(8.1f, 8.1f), 2, 0.05f, corner) < 1f);
        Assert.Equal(1f, CrouchEdge.SpeedFactor(Eye(8.1f, 8.1f), 0, -0.05f, corner));
    }

    [Fact]
    public void ACrouchedWalkerCreepsAtTheEdgeAndTipsOffIfItKeepsPushing()
    {
        var manager = Ledge();
        var camera = Standing(manager, 4.5f, 8.5f);
        var keys = Held(Key.W, Key.ControlLeft);

        // Its pace on open ground, once up to speed
        Run(camera, manager, keys, 10);
        var x0 = camera.Position.X;
        Run(camera, manager, keys, 1);
        var openStep = camera.Position.X - x0;
        Assert.True(openStep > 0f);

        // From there to the tipping point it takes far longer than its open pace would
        var start = camera.Position.X;
        var frames = 0;
        while (camera.IsGrounded && frames < 400)
        {
            Run(camera, manager, keys, 1);
            frames++;
        }
        var tipping = 8f + PlayerPhysics.PlayerRadius;
        Assert.True(frames > 2f * (tipping - start) / openStep, $"it reached the tipping point in {frames} frames");

        // But it does go over and fall
        Run(camera, manager, keys, 40);
        Assert.True(camera.Position.Y - Camera.EyeHeight < FeetY - 0.5f, "the crouched body never fell");
    }

    [Fact]
    public void AOneBlockStepDownIsAnEdgeToo()
    {
        var manager = Ledge(dropBelow: 1);
        Assert.True(CrouchEdge.SpeedFactor(Eye(8.2f, 8.5f), 0, 0.05f, manager) < 1f);

        var camera = Standing(manager, 4.5f, 8.5f);
        Run(camera, manager, Held(Key.W, Key.ControlLeft), 400);
        Assert.True(camera.Position.Y - Camera.EyeHeight < FeetY - 0.5f, "it never stepped down");
    }

    [Fact]
    public void UncrouchedBodyWalksOffTheEdge()
    {
        var manager = Ledge();
        var camera = Standing(manager, 4.5f, 8.5f);
        Run(camera, manager, Held(Key.W), 120);

        Assert.True(camera.Position.X > 9f);
        Assert.False(camera.IsGrounded);
    }

    [Fact]
    public void ACrouchedBodyAtAnEdgeWalksAlongItAsFastAsOnFlatGround()
    {
        var manager = Ledge();
        var atEdge = Standing(manager, 8.2f, 4.5f);
        var inland = Standing(manager, 3.5f, 4.5f);
        // Yaw 0: right is +Z
        Run(atEdge, manager, Held(Key.D, Key.ControlLeft), 30);
        Run(inland, manager, Held(Key.D, Key.ControlLeft), 30);

        Assert.True(atEdge.IsGrounded);
        Assert.Equal(inland.Position.Z, atEdge.Position.Z, 3);
        Assert.Equal(8.2f, atEdge.Position.X, 3);
    }

    [Fact]
    public void CrouchedBodyAtAnEdgeCanStillJumpOff()
    {
        var manager = Ledge();
        var camera = Standing(manager, 8.1f, 8.5f);
        var y = camera.Position.Y;

        Run(camera, manager, Held(Key.W, Key.Space, Key.ControlLeft), 4);
        Assert.True(camera.Position.Y > y + 0.1f, "the jump did not leave the ground");
        Run(camera, manager, Held(Key.W), 60);
        Assert.True(camera.Position.X > 9f);
    }
}
