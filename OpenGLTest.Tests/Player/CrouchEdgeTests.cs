using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Player;
using VoxelEngine.VisualTest;
using Xunit;

namespace VoxelEngine.Tests.Player;

/// <summary>
/// The crouch edge rule: a crouched body on the ground never walks off a block edge (it may lean out while any
/// part of its footprint still stands on a block), an uncrouched one does, and crouching changes nothing on
/// flat ground, along an edge or when jumping.
/// </summary>
public sealed class CrouchEdgeTests
{
    public CrouchEdgeTests() => TestContent.EnsureLoaded();

    private const float Dt = 0.05f;

    /// <summary>A floor of stone slab-high at y=0 covering x &lt; 8 (a ledge, air beyond), one block thick.</summary>
    private static ChunkManager Ledge(int dropBelow = 0)
    {
        var manager = new ChunkManager(null!);
        var chunk = new Chunk(null!, Vector3.Zero, generateBlockData: false);
        chunk.IsBlockDataReady = true;
        var stone = ContentRegistry.RequireBlock("stone").Id;
        for (var x = 0; x < 8; x++)
        for (var z = 0; z < Chunk.Size; z++)
            chunk.SetBlockRaw(x, 4, z, stone, 0);
        // Optionally a lower floor beyond the edge, a step down
        if (dropBelow > 0)
            for (var x = 8; x < Chunk.Size; x++)
            for (var z = 0; z < Chunk.Size; z++)
                chunk.SetBlockRaw(x, 4 - dropBelow, z, stone, 0);
        manager.Chunks[Vector3.Zero] = chunk;
        return manager;
    }

    private static Camera Standing(ChunkManager manager, float x, float z)
    {
        var camera = new Camera(null, null);
        // Yaw 0 looks along +X
        camera.TestTeleport(new Vector3(x, 5f + Camera.EyeHeight, z), yaw: 0f, pitch: 0f);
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
    public void CrouchedBodyWalkingAtAnEdgeStaysSupported()
    {
        var manager = Ledge();
        var camera = Standing(manager, 4.5f, 8.5f);
        Run(camera, manager, Held(Key.W, Key.ControlLeft), 120);

        Assert.True(camera.IsGrounded);
        Assert.True(BodyCollision.IsSupported(camera.Position, manager), "the crouched body left its footing");
        Assert.True(camera.Position.X > 7.5f, "it should have walked out to the edge");
    }

    [Fact]
    public void CrouchedBodyMayLeanOutOverTheEdge()
    {
        var manager = Ledge();
        var camera = Standing(manager, 4.5f, 8.5f);
        Run(camera, manager, Held(Key.W, Key.ControlLeft), 120);

        // The edge is at x = 8; the center goes past it while the footprint still stands on the block
        Assert.True(camera.Position.X > 8f);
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
    public void CrouchedBodyStopsAtAOneBlockStepDown()
    {
        var manager = Ledge(dropBelow: 1);
        var camera = Standing(manager, 4.5f, 8.5f);
        Run(camera, manager, Held(Key.W, Key.ControlLeft), 120);

        Assert.True(camera.Position.X < 8.5f, "a one-block drop is an edge");
        Assert.True(camera.Position.Y - Camera.EyeHeight > 4.9f);
    }

    [Fact]
    public void CrouchedBodyStillWalksFreelyOnFlatGround()
    {
        var manager = Ledge();
        var camera = Standing(manager, 1.5f, 8.5f);
        var startX = camera.Position.X;
        Run(camera, manager, Held(Key.W, Key.ControlLeft), 20);

        Assert.True(camera.Position.X > startX + 1f);
    }

    [Fact]
    public void CrouchedBodyAtAnEdgeSlidesAlongIt()
    {
        var manager = Ledge();
        var camera = Standing(manager, 4.5f, 8.5f);
        Run(camera, manager, Held(Key.W, Key.ControlLeft), 120);
        var z = camera.Position.Z;

        // Pushing diagonally into the edge: X is held back, Z goes on (yaw 0: forward is +X, right is +Z)
        Run(camera, manager, Held(Key.W, Key.D, Key.ControlLeft), 40);

        Assert.True(System.MathF.Abs(camera.Position.Z - z) > 1f, "it did not slide along the edge");
        Assert.True(BodyCollision.IsSupported(camera.Position, manager));
    }

    [Fact]
    public void CrouchedBodyAtAnEdgeCanStillJumpOff()
    {
        var manager = Ledge();
        var camera = Standing(manager, 4.5f, 8.5f);
        Run(camera, manager, Held(Key.W, Key.ControlLeft), 120);
        var y = camera.Position.Y;

        Run(camera, manager, Held(Key.W, Key.Space, Key.ControlLeft), 4);
        Assert.True(camera.Position.Y > y + 0.1f, "the jump did not leave the ground");
        Run(camera, manager, Held(Key.W), 60);
        Assert.True(camera.Position.X > 9f);
    }

}
