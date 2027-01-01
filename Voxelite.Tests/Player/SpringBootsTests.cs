using System;
using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.Items;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using VoxelEngine.VisualTest;
using Xunit;

namespace VoxelEngine.Tests.Player;

/// <summary>The spring boots (<see cref="GearAbility.SpringJump"/>).</summary>
public sealed class SpringBootsTests
{
    private const float Dt = 1f / 240f;

    public SpringBootsTests() => TestContent.EnsureLoaded();

    private static ChunkManager StoneFloor() => MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);

    // A body settled on the floor
    private static Camera Settled(ChunkManager chunks, bool springs, PlayerStamina? stamina = null)
    {
        var camera = new Camera(null, null) { GearSpringJump = springs, Stamina = stamina };
        camera.TestTeleport(new Vector3(8.5f, 1f + Camera.EyeHeight, 8.5f), yaw: 0f, pitch: 0f);
        var keys = new ScriptedKeyboard();
        for (var t = 0f; t < 0.5f; t += Dt) camera.Update(Dt, keys, chunks);
        Assert.True(camera.IsGrounded);
        return camera;
    }

    // One tap of Space
    private static void Jump(Camera camera, ChunkManager chunks)
    {
        var keys = new ScriptedKeyboard();
        keys.Press([Key.Space]);
        camera.Update(Dt, keys, chunks);
    }

    // How high a tap of Space lifts the eye over where it stood
    private static float JumpHeight(Camera camera, ChunkManager chunks)
    {
        var from = camera.Position.Y;
        var top = from;
        Jump(camera, chunks);
        var keys = new ScriptedKeyboard();
        for (var t = 0f; t < 1.5f; t += Dt)
        {
            top = MathF.Max(top, camera.Position.Y);
            camera.Update(Dt, keys, chunks);
        }
        return top - from;
    }

    [Fact]
    public void TheServersRiseBudgetCoversASprungJumpForAWearerOnly()
    {
        var chunks = StoneFloor();
        var rise = JumpHeight(Settled(chunks, springs: true), chunks);
        var wearer = new MovementState();
        wearer.NoteJumpApexScale(PlayerPhysics.GearJumpFactor(true), 1f);
        Assert.True(MovementRules.AirRiseBudget(0, wearer) >= rise);
        var barefoot = new MovementState();
        barefoot.NoteJumpApexScale(PlayerPhysics.GearJumpFactor(false), 1f);
        Assert.True(MovementRules.AirRiseBudget(0, barefoot) < MovementRules.AirRiseBudget(0, wearer));
    }
}
