using System;
using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Goblins;
using VoxelEngine.Items;
using VoxelEngine.Player;
using VoxelEngine.Player.Grapple;
using VoxelEngine.VisualTest;
using Xunit;

namespace VoxelEngine.Tests.Player;

/// <summary>
/// The grappling hook (<see cref="GrappleHook"/>, <see cref="GrappleSwing"/>), driven through the real
/// <see cref="PlayerPhysics"/> where the keys matter: a press of [R] throws, the hook flies (not at once) and bites the first solid
/// cell, passing plants and water, or winds back from its reach; releasing [R] calls a flying hook back and lets go of a
/// holding one with the whole swing kept; Space reels the body in, speeding up, stops it short of the hook and does
/// nothing else while the hook holds; crouch lets rope out up to the reach; a broken anchor lets go. The swing is a pendulum: the rope never lets
/// the hand past its length, slack is free fall, it keeps its energy within the drag's loss and never gains any, it is
/// the same at 30 and 240 frames a second, a hanging body rests still, and a wall stops it without ever holding a body
/// inside a block.
/// </summary>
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

    private static float Energy(Vector3 eye, Vector3 velocity) => 0.5f * velocity.LengthSquared() + PlayerPhysics.Gravity * eye.Y;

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
    public void TheRopeNeverLetsTheHandFartherThanItsLength()
    {
        var chunks = Sky();
        const float rope = 8f;
        Swing(chunks, rope, 6f, Dt, (eye, _) =>
            Assert.True(Vector3.Distance(GrappleRules.Hand(eye), Anchor) <= rope + 0.01f));
    }

    [Fact]
    public void ASwingKeepsItsEnergyWithinTheDragAndNeverGainsAny()
    {
        var chunks = Sky();
        const float rope = 8f;
        var pivot = GrappleRules.EyePivot(Anchor);
        var start = Energy(pivot + new Vector3(rope, 0f, 0f), Vector3.Zero);
        var bottom = PlayerPhysics.Gravity * (pivot.Y - rope);
        var highestFar = float.MinValue;
        Swing(chunks, rope, 2.5f, Dt, (eye, velocity) =>
        {
            Assert.True(Energy(eye, velocity) <= start + 0.05f, "the swing gained energy");
            if (eye.X < pivot.X) highestFar = MathF.Max(highestFar, eye.Y);
        });
        // On the far side it climbs back to most of the height it fell from: only the light drag takes any
        var drop = pivot.Y - (pivot.Y - rope);
        Assert.True(highestFar - (pivot.Y - rope) >= 0.8f * drop, $"the swing only climbed to {highestFar}");
        Assert.True(bottom < start);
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
    public void AHangingBodyRestsStill()
    {
        var chunks = Sky();
        const float rope = 6f;
        var eye = GrappleRules.EyePivot(Anchor) - new Vector3(0f, rope, 0f);
        var velocity = Vector3.Zero;
        for (var i = 0; i < 120; i++)
            GrappleSwing.Step(ref eye, ref velocity, Anchor, rope, 0f, false, Vector3.Zero, Dt, chunks);
        var before = eye;
        for (var i = 0; i < 60; i++)
            GrappleSwing.Step(ref eye, ref velocity, Anchor, rope, 0f, false, Vector3.Zero, Dt, chunks);
        Assert.True(Vector3.Distance(before, eye) < 1e-3f, $"the body drifted to {eye}");
        Assert.True(velocity.Length() < 0.05f);
    }

    [Fact]
    public void ASlackRopeLetsTheBodyFallFreely()
    {
        var chunks = Sky();
        var eye = GrappleRules.EyePivot(Anchor) - new Vector3(0f, 2f, 0f);
        var velocity = Vector3.Zero;
        GrappleSwing.Step(ref eye, ref velocity, Anchor, 10f, 0f, false, Vector3.Zero, 0.2f, chunks);
        // Neither held up nor pushed: the rope only acts past its length
        Assert.InRange(velocity.Y, -PlayerPhysics.Gravity * 0.2f * 1.01f, -PlayerPhysics.Gravity * 0.2f * 0.97f);
        Assert.Equal(0f, velocity.X);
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
    public void HoldingTheKeyThrowsAHookThatFliesBitesAndHoldsUntilTheKeyIsReleased()
    {
        var chunks = Sky();
        var camera = Hanger(chunks);
        Hold(camera, chunks, Dt);
        // It flies first: the anchor is several blocks off
        Assert.Equal(GrappleState.Flying, camera.Grapple.State);
        Hold(camera, chunks, 0.3f);
        Assert.True(camera.Grapple.IsAttached);
        Assert.True(GrappleRules.BitesAt(camera.Grapple.Tip, chunks));
        Assert.True(camera.Grapple.Tip.Y < AnchorCell.Y + 0.1f, "the hook bit past the block's face");

        // Held on, it neither reels nor lets go
        var rope = camera.Grapple.RopeLength;
        Hold(camera, chunks, 1f);
        Assert.True(camera.Grapple.IsAttached);
        Assert.Equal(rope, camera.Grapple.RopeLength);

        Run(camera, chunks, Dt);
        Assert.False(camera.Grapple.IsAttached);
    }

    [Fact]
    public void ReleasingTheKeyWhileTheHookFliesCallsItBack()
    {
        var chunks = Sky();
        var camera = Hanger(chunks, below: 14f);
        Hold(camera, chunks, Dt * 4f);
        Assert.Equal(GrappleState.Flying, camera.Grapple.State);
        Run(camera, chunks, Dt);
        Assert.Equal(GrappleState.Returning, camera.Grapple.State);
        Run(camera, chunks, 1f);
        Assert.Equal(GrappleState.Idle, camera.Grapple.State);
        Assert.Equal(0, camera.Grapple.BiteCount);
    }

    [Fact]
    public void AHookThatCameBackOnItsOwnIsThrownAgainOnlyByAFreshPress()
    {
        var chunks = Sky();
        var camera = Hanger(chunks);
        camera.TestTeleport(camera.Position, yaw: 0f, pitch: 0f);
        Hold(camera, chunks, 3f);
        Assert.Equal(GrappleState.Idle, camera.Grapple.State);
        Assert.Equal(1, camera.Grapple.ThrowCount);
        Run(camera, chunks, Dt);
        Hold(camera, chunks, Dt);
        Assert.Equal(2, camera.Grapple.ThrowCount);
    }

    [Fact]
    public void NoHookWornThrowsNothing()
    {
        var chunks = Sky();
        var camera = Hanger(chunks);
        camera.GearGrapple = null;
        Hold(camera, chunks, Dt);
        Assert.Equal(GrappleState.Idle, camera.Grapple.State);
    }

    // Throws the hook straight up past a goblin a few blocks over the hand and runs until it is back or holds
    private static Camera ThrowPastAGoblin(GrappleProfile hook)
    {
        var chunks = Sky();
        var camera = Hanger(chunks, below: 10f);
        camera.GearGrapple = hook;
        var goblin = new Goblin(EntityRegistry.Require("goblin"),
            GrappleRules.Hand(camera.Position) + new Vector3(0f, 4f, 0f), ammo: 0, spawnIn: false);
        Mob[] mobs = [goblin];
        var keys = new ScriptedKeyboard();
        keys.Press([Key.R]);
        camera.Update(Dt, keys, chunks, mobs);
        for (var t = 0f; t < 2f && camera.Grapple.State != GrappleState.Idle && !camera.Grapple.IsAttached; t += Dt)
            camera.Update(Dt, keys, chunks, mobs);
        return camera;
    }

    [Fact]
    public void AStrikingHookHitsTheFirstMobOnceAndComesBackWithoutHoldingOn()
    {
        var camera = ThrowPastAGoblin(Hook with { Strike = new HookStrike(4, "poison", 3f) });
        Assert.Equal(1, camera.Grapple.StrikeCount);
        Assert.IsType<Goblin>(camera.Grapple.Struck);
        Assert.Equal(GrappleState.Idle, camera.Grapple.State);
    }

    [Fact]
    public void APlainHookFliesPastAMobToTheBlockBehindIt()
    {
        var camera = ThrowPastAGoblin(Hook);
        Assert.Equal(0, camera.Grapple.StrikeCount);
        Assert.True(camera.Grapple.IsAttached);
    }

    [Fact]
    public void AHookThatMeetsNothingComesBackFromItsReach()
    {
        var chunks = Sky();
        var camera = Hanger(chunks);
        camera.TestTeleport(camera.Position, yaw: 0f, pitch: 0f);
        Hold(camera, chunks, Dt);
        var farthest = 0f;
        for (var t = 0f; t < 2f && camera.Grapple.State != GrappleState.Idle; t += Dt)
        {
            Hold(camera, chunks, Dt);
            Assert.False(camera.Grapple.IsAttached);
            farthest = MathF.Max(farthest, Vector3.Distance(GrappleRules.Hand(camera.Position), camera.Grapple.Tip));
        }
        Assert.Equal(GrappleState.Idle, camera.Grapple.State);
        Assert.InRange(farthest, Hook.Reach - 2f, Hook.Reach + 2f);
    }

    [Fact]
    public void PlantsAndWaterLetTheHookThroughAndStoneStopsIt()
    {
        var chunks = Sky();
        var from = new Vector3(2.5f, 5.5f, 8.5f);
        Set(chunks, (4, 5, 8), ContentRegistry.RequireBlock("tall_grass").Id);
        Set(chunks, (6, 5, 8), ContentRegistry.RequireBlock("water").Id);
        Set(chunks, (9, 5, 8), Stone);
        var bite = GrappleRules.FirstBite(from, Vector3.UnitX, 12f, chunks);
        Assert.NotNull(bite);
        Assert.Equal((9, 5, 8), bite.Value.BlockCell());
        Assert.True(bite.Value.X < 9.1f);
    }

    [Fact]
    public void HoldingSpaceReelsInFasterAndFasterAndStopsShortOfTheHookWithoutLettingGo()
    {
        var chunks = Sky();
        var camera = Hanger(chunks, below: 14f);
        Hold(camera, chunks, Dt);
        Hold(camera, chunks, 0.4f);
        Assert.True(camera.Grapple.IsAttached);

        var keys = new ScriptedKeyboard();
        keys.Press([Key.R, Key.Space]);
        var lastStep = 0f;
        var sped = false;
        var previous = camera.Position;
        for (var t = 0f; t < 3f; t += Dt)
        {
            camera.Update(Dt, keys, chunks);
            var step = Vector3.Distance(previous, camera.Position);
            sped |= t > 0.3f && step > lastStep + 1e-4f;
            lastStep = step;
            previous = camera.Position;
            Assert.True(camera.Grapple.IsAttached, "a hold let go");
            Assert.True(Vector3.Distance(GrappleRules.Hand(camera.Position), Anchor) >= GrappleConfig.MinRopeBlocks - 0.05f);
        }
        Assert.True(sped, "the reel never sped up");
        Assert.InRange(Vector3.Distance(GrappleRules.Hand(camera.Position), Anchor), GrappleConfig.MinRopeBlocks - 0.05f,
            GrappleConfig.MinRopeBlocks + 0.3f);
        // Letting Space go keeps the hook
        Hold(camera, chunks, 0.2f);
        Assert.True(camera.Grapple.IsAttached);
    }

    [Fact]
    public void HoldingSpaceLiftsABodyStandingOnTheGroundWithoutAJump()
    {
        var chunks = Sky();
        // Standing on a block off to the side of the anchor and well under it, looking at it
        Set(chunks, (AnchorCell.X + 4, 12, AnchorCell.Z), Stone);
        var eye = new Vector3(AnchorCell.X + 4.5f, 13f + Camera.EyeHeight, AnchorCell.Z + 0.5f);
        var aim = Anchor - GrappleRules.Hand(eye);
        var camera = new Camera(null, null) { GearGrapple = Hook };
        camera.TestTeleport(eye, MathUtils.ToDegrees(MathF.Atan2(aim.Z, aim.X)),
            MathUtils.ToDegrees(MathF.Asin(aim.Y / aim.Length())));
        Run(camera, chunks, 0.3f);
        Assert.True(camera.IsGrounded);
        Hold(camera, chunks, Dt);
        Hold(camera, chunks, 0.6f);
        Assert.True(camera.Grapple.IsAttached);

        var jumps = camera.JumpCount;
        Hold(camera, chunks, 1.5f, Key.Space);
        Assert.True(camera.Position.Y > eye.Y + 5f, $"the reel left the body at {camera.Position}");
        Assert.Equal(jumps, camera.JumpCount);
        Assert.True(camera.Grapple.IsAttached);
    }

    [Fact]
    public void CrouchLetsRopeOutUpToTheReach()
    {
        var chunks = Sky();
        var camera = Hanger(chunks, below: 4f);
        Hold(camera, chunks, Dt);
        Hold(camera, chunks, 0.3f);
        var before = camera.Grapple.RopeLength;
        Hold(camera, chunks, 1f, Key.ControlLeft);
        Assert.True(camera.Grapple.RopeLength > before + 1f);
        Hold(camera, chunks, 10f, Key.ControlLeft);
        Assert.True(camera.Grapple.RopeLength <= Hook.Reach + 1e-3f);
        Assert.True(camera.Grapple.IsAttached);
    }

    [Fact]
    public void SpaceOnTheRopeIsNoAirJumpNoGlideAndNoFlight()
    {
        var chunks = Sky();
        var camera = Hanger(chunks, below: 10f);
        camera.GearAirJump = true;
        camera.GearGlide = new GlideProfile(14f, 2.4f, 26f, 13f, "leaf");
        camera.IsCreative = true;
        Hold(camera, chunks, Dt);
        Hold(camera, chunks, 0.5f);
        Assert.True(camera.Grapple.IsAttached);
        // Quick pulls, close enough together for a double tap
        for (var i = 0; i < 4; i++)
        {
            Hold(camera, chunks, Dt * 3f, Key.Space);
            Hold(camera, chunks, Dt * 3f);
        }
        Assert.True(camera.Grapple.IsAttached);
        Assert.Equal(0, camera.AirJumpCount);
        Assert.False(camera.Glide.IsOpen);
        Assert.False(camera.IsFlying);
    }

    [Fact]
    public void ReleasingTheHookKeyLetsGoAndKeepsTheWholeSwing()
    {
        var chunks = Sky();
        var camera = Hanger(chunks, below: 8f);
        // Hang off to the side, aimed at the anchor, so the body swings through the bottom
        var eye = camera.Position + new Vector3(5f, 3f, 0f);
        var aim = Anchor - GrappleRules.Hand(eye);
        camera.TestTeleport(eye, MathUtils.ToDegrees(MathF.Atan2(aim.Z, aim.X)),
            MathUtils.ToDegrees(MathF.Asin(aim.Y / aim.Length())));
        Hold(camera, chunks, Dt);
        for (var t = 0f; t < 1f && !camera.Grapple.IsAttached; t += Dt) Hold(camera, chunks, Dt);
        Assert.True(camera.Grapple.IsAttached);
        Hold(camera, chunks, 0.5f);
        var before = camera.Velocity;
        Assert.True(camera.HorizontalVelocity.Length() > 2f, "the body never swung");

        Run(camera, chunks, Dt);
        Assert.False(camera.Grapple.IsAttached);
        // Gravity's one frame aside, letting go took nothing from the swing: the same speed the same way
        var after = camera.Velocity;
        Assert.True(after.Length() >= before.Length() * 0.97f);
        Assert.True(Vector2.Dot(Vector2.Normalize(camera.HorizontalVelocity), Vector2.Normalize(new Vector2(before.X, before.Z))) > 0.95f);
        Assert.True(after.Y >= before.Y - PlayerPhysics.Gravity * Dt * 2f);

        // And it flies on with that momentum: the air does not brake it as it does a walk
        var flung = camera.HorizontalVelocity.Length();
        Run(camera, chunks, 0.4f);
        Assert.False(camera.IsGrounded);
        Assert.True(camera.HorizontalVelocity.Length() >= flung * 0.9f);
    }

    [Fact]
    public void LettingGoWhileTheReelWindsFliesOnUpWithThePullAndNoJump()
    {
        var chunks = Sky();
        var camera = Hanger(chunks, below: 14f);
        Hold(camera, chunks, Dt);
        Hold(camera, chunks, 0.4f);
        Hold(camera, chunks, 0.4f, Key.Space);
        Assert.True(camera.Grapple.IsAttached);
        var pulled = camera.Velocity.Y;
        Assert.True(pulled > 0f);
        var (jumps, height) = (camera.JumpCount, camera.Position.Y);

        // Space still held as releasing [R] lets go
        Run(camera, chunks, Dt, Key.Space);
        Assert.False(camera.Grapple.IsAttached);
        Assert.True(camera.Velocity.Y >= pulled - PlayerPhysics.Gravity * Dt * 2f);
        Run(camera, chunks, 0.1f, Key.Space);
        Assert.True(camera.Position.Y > height);
        Assert.Equal(jumps, camera.JumpCount);
    }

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

    [Fact]
    public void ATeleportPutsTheHookAway()
    {
        var chunks = Sky();
        var camera = Hanger(chunks);
        Hold(camera, chunks, Dt);
        Hold(camera, chunks, 0.3f);
        camera.TestTeleport(camera.Position + new Vector3(0f, -10f, 0f), 0f, 0f);
        Assert.Equal(GrappleState.Idle, camera.Grapple.State);
    }

    [Fact]
    public void TheRopeNeverCoversMoreOfTheScreenNearTheEyeThanWhereItIsFullWidth()
    {
        // Past the arm's reach the drawn width over the distance (its share of the screen) only ever falls
        var last = float.MaxValue;
        for (var distance = 0.4f; distance < 30f; distance += 0.1f)
        {
            var onScreen = GrappleRope.WidthShare(distance) / distance;
            Assert.True(onScreen <= last + 1e-4f, $"the rope widens on screen at {distance} blocks");
            last = onScreen;
        }
        Assert.Equal(1f, GrappleRope.WidthShare(30f));
    }
}
