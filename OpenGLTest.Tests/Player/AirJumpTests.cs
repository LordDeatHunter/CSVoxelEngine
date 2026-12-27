using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.Player;
using VoxelEngine.VisualTest;
using Xunit;

namespace VoxelEngine.Tests.Player;

/// <summary>The cloud boots' air jump (<see cref="PlayerPhysics"/> with <see cref="Camera.GearAirJump"/>).</summary>
public sealed class AirJumpTests
{
    public AirJumpTests() => TestContent.EnsureLoaded();

    private const float Dt = 1f / 60f;
    private static readonly Key[] Space = [Key.Space];
    private static readonly Key[] None = [];

    // Facing +X; a walk starts near the -X edge so it stays inside the one loaded chunk
    private static Camera BodyAt(float feetY, float x = 8.5f)
    {
        var camera = new Camera(null, null);
        camera.TestTeleport(new Vector3(x, feetY + Camera.EyeHeight, 8.5f), yaw: 0f, pitch: 0f);
        return camera;
    }

    private static ChunkManager StoneFloor() => MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);

    // One frame with exactly these keys held
    private static void Step(Camera camera, ChunkManager chunks, ScriptedKeyboard keys, Key[] held)
    {
        keys.Press(held);
        camera.Update(Dt, keys, chunks);
    }

    private static void Run(Camera camera, ChunkManager chunks, ScriptedKeyboard keys, Key[] held, float seconds)
    {
        for (var t = 0f; t < seconds; t += Dt)
            Step(camera, chunks, keys, held);
    }

    // A body standing settled on the stone floor
    private static Camera Settled(ChunkManager chunks, ScriptedKeyboard keys, bool airJump, float x = 8.5f)
    {
        var camera = BodyAt(1f, x);
        camera.GearAirJump = airJump;
        Run(camera, chunks, keys, None, 0.5f);
        Assert.True(camera.IsGrounded);
        return camera;
    }

    [Fact]
    public void AnAirJumpGrantsExactlyOneExtraJumpAndRefillsOnLanding()
    {
        var chunks = StoneFloor();
        var keys = new ScriptedKeyboard();
        var camera = Settled(chunks, keys, airJump: true);

        Step(camera, chunks, keys, Space);
        Assert.False(camera.IsGrounded);
        Run(camera, chunks, keys, None, 0.1f);

        var airJumps = camera.AirJumpCount;
        var before = camera.VerticalVelocity;
        Step(camera, chunks, keys, Space);
        Assert.Equal(airJumps + 1, camera.AirJumpCount);
        Assert.True(camera.VerticalVelocity > before);
        Assert.True(camera.VerticalVelocity <= PlayerPhysics.JumpSpeed);

        // A second fresh press in the same airtime does nothing
        Run(camera, chunks, keys, None, 0.1f);
        before = camera.VerticalVelocity;
        Step(camera, chunks, keys, Space);
        Assert.Equal(airJumps + 1, camera.AirJumpCount);
        Assert.True(camera.VerticalVelocity < before);

        // Landing gives the charge back
        var landed = 0f;
        while (!camera.IsGrounded && landed < 5f)
        {
            Step(camera, chunks, keys, None);
            landed += Dt;
        }
        Assert.True(camera.IsGrounded);
        Step(camera, chunks, keys, Space);
        Run(camera, chunks, keys, None, 0.1f);
        Step(camera, chunks, keys, Space);
        Assert.Equal(airJumps + 2, camera.AirJumpCount);
    }
}
