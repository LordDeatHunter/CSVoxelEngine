using System;
using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.Items;
using VoxelEngine.Player;
using VoxelEngine.Player.Grapple;
using VoxelEngine.VisualTest;
using Xunit;

namespace VoxelEngine.Tests.Player;

/// <summary>The grappling hook (<see cref="GrappleHook"/>, <see cref="GrappleSwing"/>), driven through the real <see
/// cref="PlayerPhysics"/> where the keys matter.</summary>
public sealed class GrappleTests
{
    private const float Dt = 1f / 60f;
    // The anchor block hangs over open air, high enough that no swing reaches the floor
    private static readonly (int X, int Y, int Z) AnchorCell = (8, 28, 8);
    private static readonly GrappleProfile Hook = new(24f, 15f);

    public GrappleTests() => TestContent.EnsureLoaded();

    private static ushort Stone => ContentRegistry.RequireBlock("stone").Id;

    // A stone floor at y = 0 under two stacked chunks of air and the anchor block up in the second
    private static ChunkManager Sky()
    {
        var chunks = MobTestWorld.Floor(Stone);
        var upper = new Chunk(null!, new Vector3(0, 1, 0), generateBlockData: false) { IsBlockDataReady = true };
        chunks.Chunks[new Vector3(0, 1, 0)] = upper;
        Set(chunks, AnchorCell, Stone);
        return chunks;
    }

    private static void Set(ChunkManager chunks, (int X, int Y, int Z) cell, ushort id)
    {
        var chunk = chunks.Chunks[new Vector3(cell.X >> 4, cell.Y >> 4, cell.Z >> 4)];
        chunk.SetBlockRaw(cell.X & 15, cell.Y & 15, cell.Z & 15, id, 0);
    }

    // The point just inside the anchor block's underside
    private static Vector3 Anchor => new(AnchorCell.X + 0.5f, AnchorCell.Y + GrappleConfig.BiteDepthBlocks, AnchorCell.Z + 0.5f);

    // Swings a body let go of level with the anchor, rope length away, for the given seconds at the given frame time
    private static (Vector3 Eye, Vector3 Velocity) Swing(ChunkManager chunks, float rope, float seconds, float dt,
        Action<Vector3, Vector3>? each = null)
    {
        var pivot = GrappleRules.EyePivot(Anchor);
        var eye = pivot + new Vector3(rope, 0f, 0f);
        var velocity = Vector3.Zero;
        for (var t = 0f; t < seconds - 1e-4f; t += dt)
        {
            GrappleSwing.Step(ref eye, ref velocity, Anchor, rope, 0f, false, Vector3.Zero, dt, chunks);
            each?.Invoke(eye, velocity);
        }
        return (eye, velocity);
    }

    [Fact]
    public void TheSwingIsTheSameAtThirtyAndTwoHundredFortyFramesASecond()
    {
        var chunks = Sky();
        var slow = Swing(chunks, 8f, 2f, 1f / 30f);
        var fast = Swing(chunks, 8f, 2f, 1f / 240f);
        Assert.True(Vector3.Distance(slow.Eye, fast.Eye) < 0.05f, $"{slow.Eye} vs {fast.Eye}");
        Assert.True(Vector3.Distance(slow.Velocity, fast.Velocity) < 0.2f);
    }

    [Fact]
    public void AWallStopsTheSwingAndNeverHoldsTheBodyInside()
    {
        var chunks = Sky();
        // A wall right across the bottom of the swing's arc
        for (var y = 17; y <= 26; y++)
        for (var z = 4; z <= 12; z++)
            Set(chunks, (7, y, z), Stone);
        Swing(chunks, 8f, 4f, Dt, (eye, _) => Assert.False(BodyCollision.BodyCollides(eye, chunks)));
    }

    // A body hanging rope-length under the anchor, looking straight up at it, wearing the hook
    private static Camera Hanger(ChunkManager chunks, float below = 6f)
    {
        var camera = new Camera(null, null) { GearGrapple = Hook };
        camera.TestTeleport(GrappleRules.EyePivot(Anchor) - new Vector3(0f, below, 0f), yaw: 0f, pitch: 89.9f);
        return camera;
    }

    private static void Run(Camera camera, ChunkManager chunks, float seconds, params Key[] held)
    {
        var keys = new ScriptedKeyboard();
        keys.Press(held);
        for (var t = 0f; t < seconds; t += Dt)
            camera.Update(Dt, keys, chunks);
    }

    // Runs with the hook key held on, throwing the hook if it is not out, and any other keys beside it
    private static void Hold(Camera camera, ChunkManager chunks, float seconds, params Key[] held) =>
        Run(camera, chunks, seconds, [Key.R, .. held]);

    [Fact]
    public void BreakingTheAnchorBlockLetsGo()
    {
        var chunks = Sky();
        var camera = Hanger(chunks);
        Hold(camera, chunks, Dt);
        Hold(camera, chunks, 0.3f);
        Assert.True(camera.Grapple.IsAttached);
        Set(chunks, AnchorCell, 0);
        Hold(camera, chunks, Dt);
        Assert.False(camera.Grapple.IsAttached);
    }
}
