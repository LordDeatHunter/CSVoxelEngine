using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Taming;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using VoxelEngine.Player.Riding;
using VoxelEngine.Simulation;
using Xunit;

namespace VoxelEngine.Tests.Player.Riding;

/// <summary>Riding, headless.</summary>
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
