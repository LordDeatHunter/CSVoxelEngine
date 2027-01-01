using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Taming;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Entities.Wildlife.Sky;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using VoxelEngine.Player.Riding;
using VoxelEngine.Simulation;
using Xunit;

namespace VoxelEngine.Tests.Player.Riding;

/// <summary>
/// Riding, headless: the ride a rider's side runs (<see cref="MountMotion"/>) passes the server's check of it
/// (<see cref="MountMoveRules"/>) while a faster one, a hovering walker and a flyer climbing past its ceiling do not; a
/// walker steps up a block and a flyer stays under its ceiling; getting off finds a free spot beside the mount.
/// </summary>
public sealed class RidingTests
{
    private const float Dt = 1f / 60f;
    // The rate a client reports its states at
    private const int FramesPerState = 6;

    public RidingTests() => TestContent.EnsureLoaded();

    private static MountSpec SpecOf(string name) => EntityRegistry.Require(name).Mount!;

    private static (float HalfWidth, float Height) BodyOf(string name)
    {
        var mob = Assert.IsAssignableFrom<Animal>(new WildlifeManager(WildlifeSpecies.Names.Select(EntityRegistry.Require))
            .Spawn(name, new Vector3(8f, 3f, 8f), spawnIn: false));
        return (mob.BodyHalfExtent, mob.BodyHeight);
    }

    // A stone floor at y = 0, three chunks on a side and two high, so a flyer has room to climb
    private static ChunkManager OpenGround()
    {
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var chunks = new ChunkManager(null!);
        for (var cx = -1; cx <= 1; cx++)
        for (var cy = 0; cy <= 1; cy++)
        for (var cz = -1; cz <= 1; cz++)
        {
            var chunk = new Chunk(null!, new Vector3(cx, cy, cz), generateBlockData: false) { IsBlockDataReady = true };
            chunks.Chunks[new Vector3(cx, cy, cz)] = chunk;
            if (cy != 0) continue;
            for (var x = 0; x < Chunk.Size; x++)
            for (var z = 0; z < Chunk.Size; z++)
                chunk.SetBlockRaw(x, 0, z, stone, 0);
        }
        return chunks;
    }

    private static void SetStone(ChunkManager chunks, int x, int y, int z) =>
        chunks.Chunks[new Vector3(0, 0, 0)].SetBlockRaw(x, y, z, ContentRegistry.RequireBlock("stone").Id, 0);

    // Rides for the given time, reporting the feet every few frames; the verdicts the server gave
    private static List<MoveVerdict> RideAndJudge(MountMotion motion, MountSpec spec, float halfWidth, RideInput input,
        float seconds, ChunkManager chunks, float reportScale = 1f)
    {
        var verdicts = new List<MoveVerdict>();
        var state = new MountJudgeState();
        var judged = motion.Feet;
        var start = motion.Feet;
        var frames = (int)(seconds / Dt);
        for (var f = 1; f <= frames; f++)
        {
            motion.Step(input, Dt, chunks);
            if (f % FramesPerState != 0) continue;
            // A cheat reports the same path stretched out
            var reported = start + (motion.Feet - start) * reportScale;
            var verdict = MountMoveRules.Judge(judged, reported, FramesPerState * Dt, spec, halfWidth, chunks, state);
            verdicts.Add(verdict);
            if (verdict == MoveVerdict.Accepted) judged = reported;
        }
        return verdicts;
    }

    [Theory]
    [InlineData(Deer.CamelName)]
    [InlineData(Deer.OstrichName)]
    [InlineData(Boar.MooseName)]
    [InlineData(Dragonfly.EntityName)]
    public void AnHonestRideIsAcceptedAndAFasterOneIsNot(string name)
    {
        var chunks = OpenGround();
        var spec = SpecOf(name);
        var (halfWidth, height) = BodyOf(name);
        // Flat out: a walker sprinting (no stamina handed in, so it never tires)
        var forward = new RideInput(1f, 0f, Vector3.Normalize(new Vector3(1f, 0f, 0.2f)), false, false, false, Sprint: true);

        var honest = new MountMotion(spec, halfWidth, height, new Vector3(-12f, 1f, 8f), 0f);
        var verdicts = RideAndJudge(honest, spec, halfWidth, forward, 3f, chunks);
        Assert.All(verdicts, v => Assert.Equal(MoveVerdict.Accepted, v));
        Assert.True(honest.Feet.X > -12f + spec.Speed, "the mount should have covered ground");

        var cheat = new MountMotion(spec, halfWidth, height, new Vector3(-12f, 1f, 8f), 0f);
        Assert.Contains(MoveVerdict.Rejected, RideAndJudge(cheat, spec, halfWidth, forward, 3f, chunks, reportScale: 2f));
    }

    [Fact]
    public void AGroundMountOutrunsASprintingPlayer()
    {
        var spec = SpecOf(Deer.CamelName);
        Assert.False(spec.Flies);
        Assert.True(spec.Speed > PlayerPhysics.BaseSpeed * PlayerPhysics.SprintMultiplier);
    }

    [Fact]
    public void AWalkerStepsUpABlockAndJumpsButNeverHovers()
    {
        var chunks = OpenGround();
        var spec = SpecOf(Deer.CamelName);
        var (halfWidth, height) = BodyOf(Deer.CamelName);
        // A one-block step across the whole width ahead
        for (var z = 0; z < Chunk.Size; z++)
        for (var x = 10; x < Chunk.Size; x++)
            SetStone(chunks, x, 1, z);
        var motion = new MountMotion(spec, halfWidth, height, new Vector3(4f, 1f, 8f), 0f);
        var verdicts = RideAndJudge(motion, spec, halfWidth, new RideInput(1f, 0f, Vector3.UnitX, false, false, false), 2f, chunks);
        // Past the step's far end it can only have gone over it
        Assert.True(motion.Feet.X > Chunk.Size, $"the camel stopped at {motion.Feet}");
        Assert.All(verdicts, v => Assert.Equal(MoveVerdict.Accepted, v));

        // A jump leaves the ground and comes back down
        var jumper = new MountMotion(spec, halfWidth, height, new Vector3(4f, 1f, 4f), 0f);
        var top = 0f;
        for (var f = 0; f < 90; f++)
        {
            jumper.Step(new RideInput(0f, 0f, Vector3.UnitX, false, false, f < 2), Dt, chunks);
            top = MathF.Max(top, jumper.Feet.Y);
        }
        Assert.True(top > 1.5f, "the camel never left the ground");
        Assert.True(jumper.Grounded && jumper.Feet.Y < 1.01f);

        // Held up in the air it is refused once its grace runs out
        var state = new MountJudgeState();
        var air = new Vector3(4f, 3f, 4f);
        var hover = new List<MoveVerdict>();
        var from = new Vector3(4f, 1f, 4f);
        for (var t = 0; t < 30; t++)
        {
            var verdict = MountMoveRules.Judge(from, air, 0.1f, spec, halfWidth, chunks, state);
            hover.Add(verdict);
            if (verdict == MoveVerdict.Accepted) from = air;
        }
        Assert.Contains(MoveVerdict.Rejected, hover);
    }

    [Fact]
    public void AFlyerClimbsOnlyToItsCeilingAndACheatAboveItIsRefused()
    {
        var chunks = OpenGround();
        var spec = SpecOf(Dragonfly.EntityName);
        Assert.True(spec.Flies);
        var (halfWidth, height) = BodyOf(Dragonfly.EntityName);
        var motion = new MountMotion(spec, halfWidth, height, new Vector3(8f, 1f, 8f), 0f);
        var verdicts = RideAndJudge(motion, spec, halfWidth, new RideInput(0f, 0f, Vector3.UnitX, true, false, true), 10f, chunks);
        Assert.All(verdicts, v => Assert.Equal(MoveVerdict.Accepted, v));
        var height1 = motion.Feet.Y - 1f;
        Assert.True(height1 > spec.CeilingBlocks * 0.8f, $"the dragonfly only climbed {height1}");
        Assert.True(height1 <= spec.CeilingBlocks + TamingConfig.CeilingSlackBlocks, $"the dragonfly climbed to {height1}");

        // Let go, it hovers; brought down, it settles on the ground
        var hovering = motion.Feet;
        for (var f = 0; f < 60; f++) motion.Step(new RideInput(0f, 0f, Vector3.UnitX, false, false, false), Dt, chunks);
        Assert.True(MathF.Abs(motion.Feet.Y - hovering.Y) < 1f, "an idle flyer should hold its height");
        for (var f = 0; f < 600 && !motion.Grounded; f++)
            motion.Step(new RideInput(0f, 0f, Vector3.UnitX, false, true, false), Dt, chunks);
        Assert.True(motion.Grounded && motion.Feet.Y < 1.2f, $"the dragonfly never landed ({motion.Feet})");

        // A report climbing past the ceiling is refused
        var state = new MountJudgeState();
        var high = new Vector3(8f, 1f + spec.CeilingBlocks + 2f, 8f);
        Assert.Equal(MoveVerdict.Rejected, MountMoveRules.Judge(high, high + new Vector3(0f, 0.5f, 0f), 0.1f, spec, halfWidth, chunks, state));
    }

    [Fact]
    public void AGliderComesRoundInAWideTurnTheServerAcceptsAndHasACeilingOnlyUnderTheClouds()
    {
        var chunks = OpenGround();
        var spec = SpecOf(SkyManta.EntityName);
        var (halfWidth, height) = BodyOf(SkyManta.EntityName);
        var state = new MountJudgeState();

        // Flat out to the north, then the rider looks right behind
        var motion = new MountMotion(spec, halfWidth, height, new Vector3(8f, 6f, 8f), 0f);
        var judged = motion.Feet;
        var around = 0f;
        for (var f = 1; f <= 600; f++)
        {
            var before = (motion.Feet, motion.Facing);
            var look = Vector3.Normalize(new Vector3(0.05f, 0f, f < 240 ? -1f : 1f));
            motion.Step(new RideInput(1f, 0f, look, false, false, false), Dt, chunks);
            var moved = motion.Feet - before.Feet;
            Assert.True(MathF.Abs(motion.Facing - before.Facing) <= spec.TurnRate * Dt * 1.01f, "it spun round");
            if (f > 60)
            {
                var nose = new Vector2(-MathF.Sin(motion.Facing), -MathF.Cos(motion.Facing));
                Assert.True(Vector2.Dot(Vector2.Normalize(new Vector2(moved.X, moved.Z)), nose) > 0.999f, "it slid off its nose");
            }
            if (f >= 240) around += MathF.Abs(motion.Facing - before.Facing);
            if (f % FramesPerState != 0) continue;
            Assert.Equal(MoveVerdict.Accepted, MountMoveRules.Judge(judged, motion.Feet, FramesPerState * Dt, spec, halfWidth, chunks, state));
            judged = motion.Feet;
        }
        Assert.True(around > 2.5f, $"it only turned {around} radians");

        // Climbing with fresh wings all the way: held near the ground, free in the open sky
        var low = new MountMotion(spec, halfWidth, height, new Vector3(8f, 6f, 8f), 0f);
        var high = new MountMotion(spec, halfWidth, height, new Vector3(8f, TamingConfig.OpenSkyY + 1f, 8f), 0f);
        var up = new RideInput(0f, 0f, -Vector3.UnitZ, true, false, false);
        for (var f = 0; f < 600; f++)
        {
            low.Step(up, Dt, chunks);
            high.Step(up, Dt, chunks);
        }
        Assert.True(low.Feet.Y < 1f + spec.CeilingBlocks + TamingConfig.CeilingSlackBlocks, $"it climbed to {low.Feet.Y}");
        Assert.True(high.Feet.Y > TamingConfig.OpenSkyY + spec.CeilingBlocks * 2f, $"it was held at {high.Feet.Y}");
    }

    [Fact]
    public void AMountWedgedBesideALedgeRidesOffItAndIsNotRefused()
    {
        var chunks = OpenGround();
        var spec = SpecOf(Deer.CamelName);
        var (halfWidth, height) = BodyOf(Deer.CamelName);
        // A one-block ledge the ridden box's flank stands inside (a mob's own narrower body can stand so)
        for (var z = 0; z < Chunk.Size; z++)
            SetStone(chunks, 9, 1, z);
        var feet = new Vector3(9f - halfWidth * 0.5f, 1f, 8f);
        var half = MountMotion.HalfExtentsOf(spec, halfWidth);
        Assert.True(BoxSweep.IsColliding(MountMotion.BoxCenterOf(spec, feet), half, chunks));

        var motion = new MountMotion(spec, halfWidth, height, feet, 0f);
        var verdicts = RideAndJudge(motion, spec, halfWidth, new RideInput(1f, 0f, -Vector3.UnitX, false, false, false), 1f,
            chunks);
        Assert.True(motion.Feet.X < feet.X - 3f, $"the camel stayed wedged at {motion.Feet}");
        Assert.All(verdicts, v => Assert.Equal(MoveVerdict.Accepted, v));
    }

    [Fact]
    public void AMoveIntoAWallIsRefused()
    {
        var chunks = OpenGround();
        var spec = SpecOf(Deer.CamelName);
        var (halfWidth, _) = BodyOf(Deer.CamelName);
        for (var y = 1; y < 6; y++)
        for (var z = 0; z < Chunk.Size; z++)
            SetStone(chunks, 10, y, z);
        Assert.Equal(MoveVerdict.Rejected, MountMoveRules.Judge(new Vector3(9f, 1f, 8f), new Vector3(10.5f, 1f, 8f), 0.1f,
            spec, halfWidth, chunks, new MountJudgeState()));
    }

    [Theory]
    [InlineData(Deer.CamelName)]
    [InlineData(Deer.OstrichName)]
    [InlineData(Dragonfly.EntityName)]
    public void ARiderSwaysWithItsMountsStrideButStaysOverItsBody(string name)
    {
        var spec = SpecOf(name);
        var mount = Assert.IsAssignableFrom<Animal>(new WildlifeManager(WildlifeSpecies.Names.Select(EntityRegistry.Require))
            .Spawn(name, new Vector3(8f, 3f, 8f), spawnIn: false));
        var largest = 0f;
        var velocity = new Vector3(0f, 0f, -spec.Speed);
        for (var f = 0; f < 180; f++)
        {
            var center = mount.Position + velocity * Dt;
            mount.Carry(center, velocity, 0f, grounded: !spec.Flies);
            mount.TickRidden(Dt);
            var sway = MountSway.SeatOffset(mount, spec);
            Assert.True(new Vector2(sway.X, sway.Z).Length() < mount.BodyHalfExtent + spec.Seat.Y,
                $"the seat left the {name}'s body: {sway}");
            largest = MathF.Max(largest, sway.Length());
        }
        Assert.True(largest > 1e-3f, $"the {name}'s seat never moved under a ride");
    }

    [Fact]
    public void GettingOffFindsAFreeSpotBesideTheMount()
    {
        var chunks = OpenGround();
        var half = new Vector3(PlayerPhysics.PlayerRadius, PlayerPhysics.PlayerHeight * 0.5f, PlayerPhysics.PlayerRadius);
        var feet = new Vector3(8.5f, 1f, 8.5f);
        // Walled in on every side but the back (+Z)
        for (var y = 1; y < 4; y++)
        for (var i = 7; i <= 12; i++)
        {
            if (i <= 9) SetStone(chunks, i, y, 7);
            SetStone(chunks, 7, y, i);
            SetStone(chunks, 9, y, i);
        }

        Assert.True(StandingSpot.TryFind(feet, 1.2f, Vector3.UnitX, half, chunks, out var spot));
        Assert.False(BoxSweep.IsColliding(spot, half, chunks));
        Assert.True(StandingSpot.Fits(spot, half, chunks));
        Assert.True(spot.Z > 9f, $"the only open side is the back, got {spot}");

        // Boxed in on every side, there is nowhere to get off
        for (var y = 1; y < 6; y++)
        for (var x = 4; x <= 13; x++)
        for (var z = 4; z <= 13; z++)
            if (MathF.Abs(x + 0.5f - feet.X) > 0.6f || MathF.Abs(z + 0.5f - feet.Z) > 0.6f)
                SetStone(chunks, x, y, z);
        Assert.False(StandingSpot.TryFind(feet, 1.2f, Vector3.UnitX, half, chunks, out _));
    }
}
