using System;
using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.Player;
using VoxelEngine.Player.Ledge;
using VoxelEngine.VisualTest;
using Xunit;

namespace VoxelEngine.Tests.Player;

/// <summary>The ledge climb (worn <c>ledge_climb</c> gear, <see cref="LedgeClimb"/>), driven through the real <see
/// cref="PlayerPhysics"/>.</summary>
public sealed class LedgeClimbTests
{
    private const float Dt = 1f / 60f;
    // The wall runs along x = WallX, across the whole chunk; the body stands west of it facing +X (yaw 0)
    private const int WallX = 8;
    private const float StartX = WallX - PlayerPhysics.PlayerRadius - 0.05f;
    private const float Z = 8.5f;

    public LedgeClimbTests() => TestContent.EnsureLoaded();

    private static ushort Stone => ContentRegistry.RequireBlock("stone").Id;

    // The stone floor (top at y = 1) with a wall height blocks tall at x = WallX
    private static ChunkManager Wall(int height)
    {
        var chunks = MobTestWorld.Floor(Stone);
        var chunk = chunks.Chunks[Vector3.Zero];
        for (var z = 0; z < Chunk.Size; z++)
        for (var y = 1; y <= height; y++)
            chunk.SetBlockRaw(WallX, y, z, Stone, 0);
        return chunks;
    }

    private static Camera Body(bool gloves = true, PlayerStamina? stamina = null)
    {
        var camera = new Camera(null, null) { GearLedgeClimb = gloves, Stamina = stamina };
        camera.TestTeleport(new Vector3(StartX, 1f + Camera.EyeHeight, Z), yaw: 0f, pitch: 0f);
        return camera;
    }

    private static void Run(Camera camera, ChunkManager chunks, float seconds, params Key[] held)
    {
        var keys = new ScriptedKeyboard();
        keys.Press(held);
        for (var t = 0f; t < seconds; t += Dt)
            camera.Update(Dt, keys, chunks);
    }

    // Settles on the floor, then jumps with Space held until the body catches the ledge or lands again
    private static bool JumpAndHold(Camera camera, ChunkManager chunks)
    {
        Run(camera, chunks, 0.3f);
        var keys = new ScriptedKeyboard();
        keys.Press([Key.Space]);
        for (var t = 0f; t < 1.5f; t += Dt)
        {
            camera.Update(Dt, keys, chunks);
            if (camera.Ledge.IsActive) return true;
        }
        return false;
    }

    // Space and forward held until the climb is over (or a time far past its length runs out)
    private static void ClimbOver(Camera camera, ChunkManager chunks)
    {
        var keys = new ScriptedKeyboard();
        keys.Press([Key.Space, Key.W]);
        for (var t = 0f; t < 2f * LedgeGrip.PathLength / LedgeConfig.ClimbSpeed && camera.Ledge.IsActive; t += Dt)
            camera.Update(Dt, keys, chunks);
    }

    // A body hanging from a 3-high wall's top
    private static Camera Hanging(ChunkManager chunks, PlayerStamina? stamina = null)
    {
        var camera = Body(stamina: stamina);
        Assert.True(JumpAndHold(camera, chunks), "the jump should catch the ledge");
        return camera;
    }

    [Fact]
    public void SpaceAndForwardClimbUpAndOverOntoTheTop()
    {
        var chunks = Wall(3);
        var camera = Hanging(chunks);
        ClimbOver(camera, chunks);
        Assert.False(camera.Ledge.IsActive);
        Run(camera, chunks, 0.1f, Key.Space);
        Assert.True(camera.IsGrounded);
        Assert.Equal(4f, camera.Position.Y - Camera.EyeHeight, 1);
        Assert.True(camera.Position.X - PlayerPhysics.PlayerRadius > WallX, "the whole body should stand on the top");
        Assert.False(BodyCollision.BodyCollides(camera.Position, chunks));
    }

    [Fact]
    public void AnEmptyPoolLetsGoAndCannotCatchAgainUntilRested()
    {
        var chunks = Wall(3);
        var stamina = new PlayerStamina();
        var camera = Hanging(chunks, stamina);
        stamina.Drain(stamina.Current - 0.2f);
        Run(camera, chunks, 0.5f, Key.Space);
        Assert.False(camera.Ledge.IsActive);
        Assert.True(stamina.IsExhausted);
        // Space still held all the way down: no catch while exhausted
        Run(camera, chunks, 1f, Key.Space);
        Assert.False(camera.Ledge.IsActive);
        Assert.False(JumpAndHold(Body(stamina: stamina), chunks));
    }

    [Fact]
    public void TheWireByteCarriesTheHoldTheWallsAxisAndTheProgress()
    {
        Assert.Null(LedgeClimb.FromWire(LedgeClimb.ToWire(false, 0.5f, 90f)));
        foreach (var wall in new[] { 0f, 90f, 180f, -90f })
        foreach (var progress in new[] { 0f, 0.4f, 1f })
        {
            var (p, w) = LedgeClimb.FromWire(LedgeClimb.ToWire(true, progress, wall))!.Value;
            Assert.InRange(MathF.Abs(p - progress), 0f, 0.01f);
            Assert.Equal(0f, PlayerModel.WrapDegrees(w - wall), 3);
        }
    }
}
