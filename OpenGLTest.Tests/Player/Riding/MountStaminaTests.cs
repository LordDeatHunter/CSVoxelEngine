using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Taming;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Player.Riding;
using VoxelEngine.Simulation;
using Xunit;

namespace VoxelEngine.Tests.Player.Riding;

/// <summary>
/// A mount's stamina, headless: a sprinting walker tires and drops to a walk, cannot sprint or jump again until it has
/// recovered a clear share (never flickering at zero), and gets its breath back faster standing than in the air; an
/// exhausted flyer cannot rise and sinks gently to the ground with its rider.
/// </summary>
public sealed class MountStaminaTests
{
    private const float Dt = 1f / 60f;

    public MountStaminaTests() => TestContent.EnsureLoaded();

    private static MountSpec SpecOf(string name) => EntityRegistry.Require(name).Mount!;

    private static (float HalfWidth, float Height) BodyOf(string name)
    {
        var mob = Assert.IsAssignableFrom<Animal>(new WildlifeManager(WildlifeSpecies.Names.Select(EntityRegistry.Require))
            .Spawn(name, new Vector3(8f, 3f, 8f), spawnIn: false));
        return (mob.BodyHalfExtent, mob.BodyHeight);
    }

    // A long stone strip at y = 0 along +X (and room above it), so a walker can run for a long while
    private static ChunkManager LongGround(int chunksLong)
    {
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var chunks = new ChunkManager(null!);
        for (var cx = -1; cx <= chunksLong; cx++)
        for (var cy = 0; cy <= 1; cy++)
        for (var cz = 0; cz <= 0; cz++)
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

    private static float Horizontal(Vector3 v) => MathF.Sqrt(v.X * v.X + v.Z * v.Z);

    [Fact]
    public void ASprintingWalkerTiresDropsToAWalkAndOnlySprintsAgainOnceRecovered()
    {
        var spec = SpecOf(Deer.CamelName);
        Assert.True(spec.WalkSpeed < spec.Speed, "the camel should have a run above its walk");
        var (halfWidth, height) = BodyOf(Deer.CamelName);
        var stamina = new MountStamina(spec.Stamina);
        var chunks = LongGround(40);
        var motion = new MountMotion(spec, halfWidth, height, new Vector3(2f, 1f, 8f), 0f);
        var run = new RideInput(1f, 0f, Vector3.UnitX, false, false, false, Sprint: true);

        // Flat out it runs above its walk, and its stamina falls
        for (var f = 0; f < 120; f++) motion.Step(run, Dt, chunks, stamina);
        Assert.True(motion.Sprinting);
        Assert.True(Horizontal(motion.Velocity) > spec.WalkSpeed * 1.2f);
        Assert.True(stamina.Fraction < 1f);

        // Held on, it runs dry and drops to a walk
        var frames = 0;
        while (!stamina.IsExhausted && frames++ < 60 * 120) motion.Step(run, Dt, chunks, stamina);
        Assert.True(stamina.IsExhausted, "a run that never ends should tire the camel");
        for (var f = 0; f < 60; f++) motion.Step(run, Dt, chunks, stamina);
        Assert.False(motion.Sprinting);
        Assert.True(Horizontal(motion.Velocity) <= spec.WalkSpeed + 0.01f, $"an exhausted camel ran at {motion.Velocity}");

        // Out of breath it does not jump
        var standing = new MountMotion(spec, halfWidth, height, new Vector3(4f, 1f, 4f), 0f);
        for (var f = 0; f < 30; f++)
            standing.Step(new RideInput(0f, 0f, Vector3.UnitX, false, false, true), Dt, chunks, stamina);
        Assert.True(standing.Grounded && standing.Feet.Y < 1.01f, "an exhausted camel jumped");

        // Still asked to run, it walks without a single sprinting frame until it is clear of exhaustion
        var sprinted = false;
        frames = 0;
        while (stamina.IsExhausted && frames++ < 60 * 120)
        {
            motion.Step(run, Dt, chunks, stamina);
            sprinted |= motion.Sprinting;
        }
        Assert.False(stamina.IsExhausted, "a walking camel should recover");
        Assert.False(sprinted, "the camel sprinted before it recovered");
        Assert.True(stamina.Fraction >= TamingConfig.StaminaRecoverShare - 1e-3f);
        motion.Step(run, Dt, chunks, stamina);
        Assert.True(motion.Sprinting, "a recovered camel should run again");
    }

    [Fact]
    public void AMountRecoversFasterStandingThanInTheAir()
    {
        var spec = SpecOf(Deer.CamelName).Stamina;
        var resting = new MountStamina(spec);
        var moving = new MountStamina(spec);
        foreach (var pool in new[] { resting, moving })
        {
            // Emptied by a long run, then past the pause after it
            for (var f = 0; f < 60 * 60 && !pool.IsExhausted; f++) pool.Tick(Dt, MountEffort.Sprinting);
            Assert.True(pool.IsExhausted);
        }
        for (var f = 0; f < 120; f++)
        {
            resting.Tick(Dt, MountEffort.Resting);
            moving.Tick(Dt, MountEffort.Moving);
        }
        Assert.True(resting.Fraction > moving.Fraction);
        Assert.True(moving.Fraction > 0f, "it still gets some breath back on the move");
    }

    [Fact]
    public void AnExhaustedFlyerCannotRiseAndSinksGentlyToTheGround()
    {
        var spec = SpecOf(Dragonfly.EntityName);
        var (halfWidth, height) = BodyOf(Dragonfly.EntityName);
        var chunks = LongGround(1);
        var stamina = new MountStamina(spec.Stamina);
        var motion = new MountMotion(spec, halfWidth, height, new Vector3(8f, 1f, 8f), 0f);
        var climb = new RideInput(0f, 0f, Vector3.UnitX, true, false, true);

        // Climbing costs it breath
        for (var f = 0; f < 60; f++) motion.Step(climb, Dt, chunks, stamina);
        Assert.True(motion.Feet.Y > 2f, "the dragonfly never took off");
        Assert.True(stamina.Fraction < 1f);

        // Spent (as a long climb leaves it), it stops rising and comes down slowly, never faster than its gentle sink,
        // even with its rider still asking it up
        for (var f = 0; f < 60 * 60 && !stamina.IsExhausted; f++) stamina.Tick(Dt, MountEffort.Climbing);
        Assert.True(stamina.IsExhausted);
        var top = motion.Feet.Y;
        var landed = false;
        for (var f = 0; f < 60 * 30 && !landed; f++)
        {
            var before = motion.Feet.Y;
            motion.Step(climb, Dt, chunks, stamina);
            Assert.True(motion.Feet.Y <= before + 1e-3f, "an exhausted flyer rose");
            Assert.True(before - motion.Feet.Y <= TamingConfig.ExhaustedSinkSpeed * Dt + 1e-3f, "an exhausted flyer dropped");
            landed = motion.Grounded;
        }
        Assert.True(top > 2f);
        Assert.True(landed && motion.Feet.Y < 1.2f, $"the spent dragonfly never came down ({motion.Feet})");
    }
}
