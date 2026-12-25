using System;
using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.Items;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using VoxelEngine.Player.Glide;
using VoxelEngine.VisualTest;
using Xunit;

namespace VoxelEngine.Tests.Player;

/// <summary>
/// The glider (<see cref="GlideWing"/>), driven through the real <see cref="PlayerPhysics"/> where the keys matter: Space
/// in the air opens it, again folds it, and so do the ground, water and flight; it never gains height, whatever the look
/// and whatever rise it was opened in; the look steers it, down for speed and up to slow; a drop carries the body far; and
/// a pair of cloud boots jumps first. The server's own check (<see cref="GlideClaim"/>) refuses a climb, a glide with
/// nothing worn, one through a blow and a plain fall that calls itself a glide.
/// </summary>
public sealed class GlideTests
{
    private const float Dt = 1f / 60f;
    private static readonly GlideProfile Leaf = new(14f, 2.4f, 26f, 13f, "leaf");
    private static readonly Key[] Space = [Key.Space];

    public GlideTests() => TestContent.EnsureLoaded();

    private static ChunkManager Ground() => MobTestWorld.WideFloor(ContentRegistry.RequireBlock("stone").Id);

    // A body in the air over the middle of the floor, wearing the leaf
    private static Camera Falling(float feetY, float pitch = 0f)
    {
        var camera = new Camera(null, null) { GearGlide = Leaf };
        camera.TestTeleport(new Vector3(0.5f, feetY + Camera.EyeHeight, 0.5f), yaw: 0f, pitch);
        return camera;
    }

    private static void Run(Camera camera, ChunkManager chunks, float seconds, params Key[] held)
    {
        var keys = new ScriptedKeyboard();
        keys.Press(held);
        for (var t = 0f; t < seconds; t += Dt)
            camera.Update(Dt, keys, chunks);
    }

    // A fresh press of Space: a frame up, a frame down
    private static void Press(Camera camera, ChunkManager chunks)
    {
        Run(camera, chunks, Dt);
        Run(camera, chunks, Dt, Space);
    }

    private static Vector3 Look(float yaw, float pitch) => Vector3Utils.FromYawPitch(yaw, pitch);

    // An open wing flown level until its speeds have settled
    private static GlideWing Settled(float pitch)
    {
        var wing = new GlideWing();
        Assert.True(wing.TryOpen(Leaf, Vector3.Zero, Look(0f, 0f)));
        for (var t = 0f; t < 20f; t += Dt) wing.Step(Dt, Look(0f, pitch));
        return wing;
    }

    [Fact]
    public void SpaceInTheAirOpensItAndAgainFoldsIt()
    {
        var chunks = Ground();
        var camera = Falling(12f);
        Press(camera, chunks);
        Assert.True(camera.Glide.IsOpen);
        Assert.True(camera.HandsTaken);
        // Holding the key on does nothing more
        Run(camera, chunks, 0.3f, Space);
        Assert.True(camera.Glide.IsOpen);
        Press(camera, chunks);
        Assert.False(camera.Glide.IsOpen);
        Assert.False(camera.HandsTaken);
    }

    [Fact]
    public void NothingWornOrGroundUnderTheFeetOpensNothing()
    {
        var chunks = Ground();
        var bare = Falling(12f);
        bare.GearGlide = null;
        Press(bare, chunks);
        Assert.False(bare.Glide.IsOpen);

        var standing = Falling(1.05f);
        Run(standing, chunks, 0.5f);
        Assert.True(standing.IsGrounded);
        Press(standing, chunks);
        Assert.False(standing.Glide.IsOpen);
    }

    [Fact]
    public void TheGroundAndWaterFoldIt()
    {
        var chunks = Ground();
        var camera = Falling(4f, pitch: -89f);
        Press(camera, chunks);
        Assert.True(camera.Glide.IsOpen);
        for (var t = 0f; t < 4f && camera.Glide.IsOpen; t += Dt) Run(camera, chunks, Dt);
        Assert.False(camera.Glide.IsOpen);
        Assert.True(camera.IsGrounded);

        var pool = MobTestWorld.Pool(6);
        var diver = new Camera(null, null) { GearGlide = Leaf };
        diver.TestTeleport(new Vector3(4.5f, 9f + Camera.EyeHeight, 8.5f), yaw: 0f, pitch: -89f);
        Press(diver, pool);
        Assert.True(diver.Glide.IsOpen);
        for (var t = 0f; t < 4f && diver.Glide.IsOpen; t += Dt) Run(diver, pool, Dt);
        Assert.False(diver.Glide.IsOpen);
        Assert.False(diver.IsGrounded);
    }

    [Fact]
    public void CloudBootsJumpFirstAndTheNextPressOpensIt()
    {
        var chunks = Ground();
        var camera = Falling(1.05f);
        camera.GearAirJump = true;
        Run(camera, chunks, 0.5f);
        Run(camera, chunks, Dt, Space);
        Run(camera, chunks, 0.1f);
        var jumps = camera.AirJumpCount;
        Run(camera, chunks, Dt, Space);
        Assert.Equal(jumps + 1, camera.AirJumpCount);
        Assert.False(camera.Glide.IsOpen);
        Press(camera, chunks);
        Assert.True(camera.Glide.IsOpen);
        Assert.Equal(jumps + 1, camera.AirJumpCount);
    }

    [Theory]
    [InlineData(89f)]
    [InlineData(30f)]
    [InlineData(0f)]
    [InlineData(-89f)]
    public void ItNeverGainsHeightEvenOpenedInARise(float pitch)
    {
        var wing = new GlideWing();
        Assert.True(wing.TryOpen(Leaf, new Vector3(8f, 12f, 0f), Look(0f, pitch)));
        for (var t = 0f; t < 10f; t += Dt)
            Assert.True(wing.Step(Dt, Look(t * 90f, pitch)).Y <= 0f);
        // Nor does it hang still
        Assert.True(wing.Sink > 0.5f);
    }

    [Fact]
    public void PullingUpOutOfADiveNeverClimbs()
    {
        var wing = Settled(-60f);
        for (var t = 0f; t < 5f; t += Dt)
            Assert.True(wing.Step(Dt, Look(0f, 80f)).Y < 0f);
    }

    [Fact]
    public void LookingDownIsFasterAndLowerAndLookingUpSlower()
    {
        var level = Settled(0f);
        var dive = Settled(-60f);
        var slow = Settled(45f);
        Assert.True(dive.Speed > level.Speed && dive.Sink > level.Sink);
        Assert.True(slow.Speed < level.Speed && slow.Sink <= level.Sink);
        Assert.True(slow.Sink > 0f);
    }

    [Fact]
    public void ItTurnsAfterTheLookAndBanksIntoTheTurn()
    {
        var wing = Settled(0f);
        wing.Step(Dt, Look(60f, 0f));
        Assert.True(wing.Bank > 0f);
        for (var t = 0f; t < 6f; t += Dt) wing.Step(Dt, Look(60f, 0f));
        var going = Vector3.Normalize(wing.Step(Dt, Look(60f, 0f)) with { Y = 0f });
        Assert.True(Vector3.Distance(going, Look(60f, 0f)) < 0.05f, $"{going}");
        Assert.True(MathF.Abs(wing.Bank) < 0.1f);
    }

    [Fact]
    public void AShippedGliderCarriesASixtyBlockDropAFewHundredBlocks()
    {
        var leaf = ((GearItem)ContentRegistry.RequireItem("leaf_glider")).Info.Glide!;
        var wing = new GlideWing();
        Assert.True(wing.TryOpen(leaf, Vector3.Zero, Look(0f, 0f)));
        var at = Vector3.Zero;
        while (at.Y > -60f) at += wing.Step(Dt, Look(0f, 0f)) * Dt;
        Assert.InRange(at.X, 200f, 600f);
    }

    [Fact]
    public void ASlowedBodyGlidesNoFasterThanItsPace()
    {
        var wing = Settled(0f);
        var velocity = wing.Step(Dt, Look(0f, 0f), topSpeed: 5f);
        Assert.True(new Vector2(velocity.X, velocity.Z).Length() <= 5.001f);
    }

    [Fact]
    public void TheServerTakesAGlideDownAndRefusesAClimb()
    {
        var claim = new GlideClaim();
        var eye = new Vector3(0f, 100f, 0f);
        Assert.True(claim.Judge(true, 0.0, 0.05, eye, eye, false, Leaf, 100));
        for (var i = 1; i < 200; i++)
        {
            var next = eye + new Vector3(Leaf.Speed, -Leaf.Sink, 0f) * 0.05f;
            Assert.True(claim.Judge(true, i * 0.05, 0.05, eye, next, false, Leaf, 100));
            eye = next;
        }
        Assert.False(claim.Judge(true, 10.0, 0.05, eye, eye + new Vector3(0f, 0.5f, 0f), false, Leaf, 100));
        Assert.False(claim.IsOpen);
    }

    [Fact]
    public void TheServerRefusesAClimbMadeOfStepsTooSmallToSee()
    {
        var claim = new GlideClaim();
        var eye = new Vector3(0f, 100f, 0f);
        Assert.True(claim.Judge(true, 0.0, 0.05, eye, eye, false, Leaf, 100));
        var held = true;
        for (var i = 1; i < 200 && held; i++)
        {
            var next = eye + new Vector3(0f, GlideConfig.ServerRiseSlackBlocks * 0.5f, 0f);
            held = claim.Judge(true, i * 0.05, 0.05, eye, next, false, Leaf, 100);
            eye = next;
        }
        Assert.False(held);
    }

    [Fact]
    public void TheServerRefusesAGlideWithNothingWornInWaterOrThroughABlow()
    {
        var eye = new Vector3(0f, 100f, 0f);
        Assert.False(new GlideClaim().Judge(true, 0.0, 0.05, eye, eye, false, null, 100));
        Assert.False(new GlideClaim().Judge(true, 0.0, 0.05, eye, eye, true, Leaf, 100));

        var claim = new GlideClaim();
        Assert.True(claim.Judge(true, 0.0, 0.05, eye, eye, false, Leaf, 100));
        Assert.False(claim.Judge(true, 0.05, 0.05, eye, eye, false, Leaf, 90));
        // Nor does it open again at once
        Assert.False(claim.Judge(true, 0.1, 0.05, eye, eye, false, Leaf, 90));
        Assert.True(claim.Judge(true, 0.05 + GlideConfig.ReopenSeconds, 0.05, eye, eye, false, Leaf, 90));
    }

    [Fact]
    public void ABodyThatJustFallsRunsOutOfItsClaim()
    {
        var claim = new GlideClaim();
        var eye = new Vector3(0f, 400f, 0f);
        var fall = 0f;
        var held = true;
        for (var i = 0; i < 120 && held; i++)
        {
            fall += PlayerPhysics.Gravity * 0.05f;
            var next = eye - new Vector3(0f, fall * 0.05f, 0f);
            held = claim.Judge(true, i * 0.05, 0.05, eye, next, false, Leaf, 100);
            eye = next;
        }
        Assert.False(held);
    }
}
