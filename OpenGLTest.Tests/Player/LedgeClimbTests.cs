using System;
using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.Player;
using VoxelEngine.Player.Ledge;
using VoxelEngine.VisualTest;
using Xunit;

namespace VoxelEngine.Tests.Player;

/// <summary>
/// The ledge climb (worn <c>ledge_climb</c> gear, <see cref="LedgeClimb"/>), driven through the real
/// <see cref="PlayerPhysics"/>: a standing jump at a wall catches its top when the head reaches over it (a 3-high wall)
/// and never when it cannot (a 4-high one); Space alone hangs still, Space and forward climb up and over onto the top,
/// letting forward go slides back for free, the climb costs more than the hang, an empty or exhausted pool lets go and
/// cannot catch again; without the gear, or without room for the body on top, there is no grab or no climb; room made
/// meanwhile is climbed, a stair's riser ends the climb on its tread, and a shove off the hold lets go. The pose faces
/// the held wall, the head with it but for a slight tilt toward the look, and turns back to the look without a snap.
/// </summary>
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
    public void AStandingJumpCatchesAThreeHighWallButNeverAFourHighOne()
    {
        Assert.True(JumpAndHold(Body(), Wall(3)));
        Assert.False(JumpAndHold(Body(), Wall(4)));
    }

    [Fact]
    public void WithoutTheGearAJumpAtTheWallCatchesNothing()
    {
        Assert.False(JumpAndHold(Body(gloves: false), Wall(3)));
    }

    [Fact]
    public void AJumpOntoABlockTheBodyClearsByItselfIsNoGrab()
    {
        // One block high: the jump carries the feet over it, so it is a jump onto it
        Assert.False(JumpAndHold(Body(), Wall(1)));
    }

    [Fact]
    public void SpaceAloneHangsStillWithTheHeadOverTheEdge()
    {
        var chunks = Wall(3);
        var camera = Hanging(chunks);
        Run(camera, chunks, 0.3f, Key.Space);
        var hang = camera.Position;
        Run(camera, chunks, 2f, Key.Space);
        Assert.True(camera.Ledge.IsActive);
        Assert.Equal(hang.Y, camera.Position.Y, 3);
        // The eye over the wall's top, the feet under it
        Assert.True(camera.Position.Y > 4f && camera.Position.Y - Camera.EyeHeight < 4f);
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
    public void SpaceStillHeldOnTopDoesNotJumpUntilLetGo()
    {
        var chunks = Wall(3);
        var camera = Hanging(chunks);
        ClimbOver(camera, chunks);
        Assert.False(camera.Ledge.IsActive);
        var jumps = camera.JumpCount;
        Run(camera, chunks, 0.5f, Key.Space);
        Assert.Equal(jumps, camera.JumpCount);
        Run(camera, chunks, 0.1f);
        Run(camera, chunks, 0.1f, Key.Space);
        Assert.Equal(jumps + 1, camera.JumpCount);
    }

    [Fact]
    public void LettingForwardGoSlidesBackToTheHangForFree()
    {
        var chunks = Wall(3);
        var stamina = new PlayerStamina();
        var camera = Hanging(chunks, stamina);
        var hangY = camera.Ledge.Grip.HangEye.Y;
        Run(camera, chunks, 0.6f, Key.Space, Key.W);
        var raised = camera.Position.Y;
        var progress = camera.Ledge.Progress;
        Assert.True(raised > hangY + 0.3f);
        var paid = stamina.Current;
        Run(camera, chunks, 0.3f, Key.Space);
        Assert.True(camera.Ledge.Progress < progress && camera.Ledge.Progress > 0f, "it should be sliding back");
        Assert.True(camera.Position.Y < raised);
        Assert.Equal(paid, stamina.Current, 4);
        // All the way back it hangs where it caught the ledge, and forward climbs again from there
        Run(camera, chunks, 2f, Key.Space);
        Assert.Equal(hangY, camera.Position.Y, 3);
        Run(camera, chunks, 0.3f, Key.Space, Key.W);
        Assert.True(camera.Position.Y > hangY);
    }

    [Fact]
    public void TheClimbCostsMoreThanTheHang()
    {
        var chunks = Wall(3);
        var hangPool = new PlayerStamina();
        var climbPool = new PlayerStamina();
        var hanger = Hanging(chunks, hangPool);
        var climber = Hanging(chunks, climbPool);
        var startHang = hangPool.Current;
        var startClimb = climbPool.Current;
        Run(hanger, chunks, 1f, Key.Space);
        Run(climber, chunks, 1f, Key.Space, Key.W);
        Assert.True(hangPool.Current < startHang, "the hang should cost something");
        Assert.True(startClimb - climbPool.Current > startHang - hangPool.Current);
    }

    [Fact]
    public void NothingRefillsOnTheLedge()
    {
        var chunks = Wall(3);
        var stamina = new PlayerStamina();
        var camera = Hanging(chunks, stamina);
        Run(camera, chunks, 0.6f, Key.Space, Key.W);
        var before = stamina.Current;
        // Sliding back pays nothing and refills nothing either
        Run(camera, chunks, 1.5f, Key.Space);
        Assert.True(stamina.Current <= before);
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
    public void LettingSpaceGoDropsTheBody()
    {
        var chunks = Wall(3);
        var camera = Hanging(chunks);
        var hang = camera.Position.Y;
        Run(camera, chunks, 0.3f);
        Assert.False(camera.Ledge.IsActive);
        Assert.True(camera.Position.Y < hang - 0.5f);
    }

    [Fact]
    public void WithoutRoomOnTopTheBodyHangsButCannotClimb()
    {
        var chunks = Wall(3);
        // A block a body height over the top, right over the edge: the hands fit, the body does not
        var chunk = chunks.Chunks[Vector3.Zero];
        for (var z = 0; z < Chunk.Size; z++)
            chunk.SetBlockRaw(WallX, 5, z, Stone, 0);
        var camera = Hanging(chunks);
        Assert.False(camera.Ledge.CanClimb);
        var hangY = camera.Ledge.Grip.HangEye.Y;
        Run(camera, chunks, 3f, Key.Space, Key.W);
        Assert.True(camera.Ledge.IsActive);
        Assert.Equal(hangY, camera.Position.Y, 3);
    }

    [Fact]
    public void BreakingTheEdgeDropsTheBody()
    {
        var chunks = Wall(3);
        var camera = Hanging(chunks);
        var chunk = chunks.Chunks[Vector3.Zero];
        for (var z = 0; z < Chunk.Size; z++)
            chunk.SetBlockRaw(WallX, 3, z, 0, 0);
        var hang = camera.Position.Y;
        Run(camera, chunks, 0.2f, Key.Space);
        // The body drops; with Space still held it may catch the new, lower edge, never the old one
        Assert.True(camera.Position.Y < hang - 0.5f);
        Assert.True(!camera.Ledge.IsActive || camera.Ledge.Grip.Top < 4f);
    }

    // The fall damage a body dropped from high over the wall's foot takes, Space held all the way down until it lands
    // (or, caught, until it lets go after a moment on the ledge), watched as LocalPlayer watches it
    private static int DropDamage(bool gloves)
    {
        var chunks = Wall(3);
        var camera = Body(gloves);
        camera.TestTeleport(new Vector3(StartX, 14f + Camera.EyeHeight, Z), yaw: 0f, pitch: 0f);
        var fall = new FallTracker();
        var keys = new ScriptedKeyboard();
        var damage = 0;
        var caughtFor = 0f;
        for (var t = 0f; t < 4f; t += Dt)
        {
            if (camera.Ledge.IsActive) caughtFor += Dt;
            keys.Press(t < 1.5f && caughtFor < 0.5f ? [Key.Space] : []);
            camera.Update(Dt, keys, chunks);
            damage += fall.Observe(camera.Position.Y - Camera.EyeHeight, camera.IsGrounded, flying: false, inWater: false,
                creative: false, FallTracker.DefaultMaxStepBlocks, caught: camera.Ledge.IsActive);
        }
        Assert.True(camera.IsGrounded);
        return damage;
    }

    [Fact]
    public void ALedgeCaughtOnTheWayDownEndsTheFall()
    {
        Assert.True(DropDamage(gloves: false) > 0, "the uncaught drop should hurt");
        Assert.Equal(0, DropDamage(gloves: true));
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

    [Fact]
    public void TheGripFacesTheWallItHolds()
    {
        var chunks = Wall(3);
        // The wall is east of the body: yaw 0 looks along +X
        Assert.Equal(0f, PlayerModel.WrapDegrees(Hanging(chunks).Ledge.Grip.WallYaw), 3);
    }

    [Fact]
    public void RoomMadeOverAnUnclimbableLedgeIsClimbedWithoutLettingGo()
    {
        var chunks = Wall(3);
        var chunk = chunks.Chunks[Vector3.Zero];
        for (var z = 0; z < Chunk.Size; z++)
            chunk.SetBlockRaw(WallX, 5, z, Stone, 0);
        var camera = Hanging(chunks);
        Run(camera, chunks, 0.5f, Key.Space, Key.W);
        Assert.False(camera.Ledge.CanClimb);
        for (var z = 0; z < Chunk.Size; z++)
            chunk.SetBlockRaw(WallX, 5, z, 0, 0);
        ClimbOver(camera, chunks);
        Assert.False(camera.Ledge.IsActive);
        Run(camera, chunks, 0.1f, Key.Space);
        Assert.True(camera.IsGrounded);
        Assert.Equal(4f, camera.Position.Y - Camera.EyeHeight, 1);
    }

    [Fact]
    public void AWallToppedByAStairIsClimbedOntoItsLowTread()
    {
        var chunks = Wall(2);
        var stairs = ContentRegistry.RequireBlock("oak_planks_stairs").Id;
        // Facing east: the low tread toward the body, the riser half a block behind the wall's face
        var chunk = chunks.Chunks[Vector3.Zero];
        for (var z = 0; z < Chunk.Size; z++)
            chunk.SetBlockRaw(WallX, 3, z, stairs, 3);
        var camera = Hanging(chunks);
        Assert.Equal(3.5f, camera.Ledge.Grip.Top, 2);
        Assert.True(camera.Ledge.CanClimb);
        ClimbOver(camera, chunks);
        Assert.False(camera.Ledge.IsActive);
        Run(camera, chunks, 0.1f, Key.Space);
        Assert.True(camera.IsGrounded);
        Assert.Equal(3.5f, camera.Position.Y - Camera.EyeHeight, 1);
        Assert.False(BodyCollision.BodyCollides(camera.Position, chunks));
    }

    [Fact]
    public void AShoveOffTheHoldLetsGoWhereItLeftTheBody()
    {
        var chunks = Wall(3);
        var camera = Hanging(chunks);
        Run(camera, chunks, 0.3f, Key.Space);
        // As a falling block's or a door's push moves it, between two physics frames
        var shoved = camera.Position - new Vector3(0.5f, 0f, 0f);
        camera.SetPosition(shoved);
        Run(camera, chunks, Dt, Key.Space);
        Assert.False(camera.Ledge.IsActive);
        Assert.Equal(shoved.X, camera.Position.X, 3);
    }

    // The model posed for seconds with the hold at progress (null for none) on the wall at wallYaw
    private static void Pose(PlayerModel model, float? progress, float wallYaw, float seconds, float lookYaw = 0f)
    {
        for (var t = 0f; t < seconds; t += Dt)
        {
            model.SetLedge(progress, wallYaw, lookYaw);
            model.Update(Dt, 0f);
        }
    }

    [Fact]
    public void ACatchOfAnotherWallSoonAfterLettingGoFacesThatWall()
    {
        var model = new PlayerModel { BodyYawLags = false };
        model.SetLook(0f, 0f);
        Pose(model, 0f, 0f, 0.5f);
        Pose(model, null, 0f, 0.1f);
        Pose(model, 0f, 90f, 0.5f);
        Assert.InRange(model.DrawnBodyYaw(0f), 88f, 90.01f);
    }

    [Fact]
    public void LettingGoTurnsTheBodyBackToTheLookWithoutASnap()
    {
        const float look = 150f;
        var model = new PlayerModel { BodyYawLags = false };
        model.SetLook(look, 0f);
        Pose(model, 0f, 0f, 0.5f);
        var last = model.DrawnBodyYaw(look);
        Assert.InRange(last, -2f, 2f);
        var steepest = 0f;
        for (var t = 0f; t < 1f; t += Dt)
        {
            model.SetLedge(null, 0f, look);
            model.Update(Dt, 0f);
            var yaw = model.DrawnBodyYaw(look);
            steepest = MathF.Max(steepest, MathF.Abs(PlayerModel.WrapDegrees(yaw - last)));
            last = yaw;
        }
        Assert.Equal(0f, PlayerModel.WrapDegrees(last - look), 0);
        Assert.True(steepest < look / 4f, $"the body turned {steepest} degrees in one frame");
    }

    // The way the drawn head faces
    private static Vector3 HeadFacing(PlayerModel model, float lookYaw, float pitch) =>
        Vector3.TransformNormal(-Vector3.UnitZ, model.GetPartMatrix("Head", new Vector3(0f, Camera.EyeHeight, 0f), lookYaw, pitch));

    private static float DegreesBetween(Vector3 a, Vector3 b) =>
        MathUtils.ToDegrees(MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(a), Vector3.Normalize(b)), -1f, 1f)));

    [Theory]
    [InlineData(true, 0f)]
    [InlineData(true, 0.5f)]
    [InlineData(false, 0f)]
    [InlineData(false, 0.5f)]
    public void TheHeadFacesTheWallAndNeverJumpsAsTheLookTurnsRightRound(bool lags, float progress)
    {
        var wall = Vector3.UnitX;
        var model = new PlayerModel { BodyYawLags = lags };
        model.SetLook(0f, 0f);
        Pose(model, progress, 0f, 1f);
        var last = HeadFacing(model, 0f, 0f);
        // Straight at the wall it faces the wall level, however far the torso leans over the edge
        Assert.True(DegreesBetween(last, wall) < 1f);
        const float turnStep = 4f;
        for (var look = 0f; look <= 720f; look += turnStep)
        {
            var pitch = 80f * MathF.Sin(look * 0.01f);
            model.SetLook(look, pitch);
            Pose(model, progress, 0f, Dt, look);
            var facing = HeadFacing(model, look, pitch);
            Assert.True(DegreesBetween(facing, wall) < 35f, $"the head left the wall at look {look}");
            Assert.True(DegreesBetween(facing, last) < turnStep, $"the head jumped at look {look}");
            last = facing;
        }
    }

    [Theory]
    [InlineData(60f)]
    [InlineData(-60f)]
    public void TheHeadTiltsTowardTheLook(float look)
    {
        var model = new PlayerModel();
        model.SetLook(look, 0f);
        Pose(model, 0f, 0f, 1f, look);
        var ahead = HeadFacing(model, look, 0f);
        Assert.Equal(MathF.Sign(look), MathF.Sign(ahead.Z));
        Assert.True(HeadFacing(model, look, 45f).Y > ahead.Y);
        Assert.True(HeadFacing(model, look, -45f).Y < ahead.Y);
    }

    [Fact]
    public void TheOrbitBodyStaysOnTheWallWhileTheCameraLooksAwayAndForwardClimbs()
    {
        var chunks = Wall(3);
        var camera = Body();
        camera.TestSetMode(CameraMode.Orbit);
        Assert.True(JumpAndHold(camera, chunks));
        camera.TestSetCameraLook(150f, 0f);
        var steps = 0;
        var keys = new ScriptedKeyboard();
        keys.Press([Key.Space, Key.W]);
        while (camera.Ledge.IsActive && steps++ < 600)
        {
            Assert.InRange(PlayerModel.WrapDegrees(camera.PlayerYaw), -1f, 1f);
            camera.Update(Dt, keys, chunks);
        }
        Assert.InRange(steps, 10, 599);
    }
}
