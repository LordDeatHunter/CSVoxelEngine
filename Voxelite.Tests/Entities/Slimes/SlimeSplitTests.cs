using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Goblins;
using VoxelEngine.Entities.Slimes;
using VoxelEngine.Player;
using VoxelEngine.Simulation;
using Xunit;

namespace VoxelEngine.Tests.Entities.Slimes;

/// <summary>Slime splitting.</summary>
public sealed class SlimeSplitTests
{
    public SlimeSplitTests() => TestContent.EnsureLoaded();

    private const float Dt = 1f / 60f;

    private static EntityType SlimeType => EntityRegistry.Require("slime");

    private static Vector3 GroundBody(float x, float z, int size) => new(x, 1f + Slime.HalfExtentFor(size), z);

    // A player well clear of the slimes on the floor, so nothing touches or despawns them.
    private static Camera FarPlayer()
    {
        var camera = new Camera(null, null);
        camera.TestTeleport(new Vector3(14.5f, 1f + Camera.EyeHeight, 14.5f), yaw: 0f, pitch: 0f);
        return camera;
    }

    // The damage that takes a slime from where it stands to exactly half its pool (rounded down)
    private static int ToHalf(Slime slime) => slime.Health - slime.MaxHealth / 2;

    [Fact]
    public void OnlyAHitAcrossTheHalfLineThatTheSlimeSurvivesSplits()
    {
        const int max = 20;
        var large = SlimeSize.Max;
        Assert.True(SlimeSize.SplitsOnHit(max, max / 2, max, large));
        Assert.True(SlimeSize.SplitsOnHit(max / 2 + 1, 1, max, large));
        Assert.False(SlimeSize.SplitsOnHit(max, max / 2 + 1, max, large)); // still above half
        Assert.False(SlimeSize.SplitsOnHit(max, 0, max, large));           // a killing blow
        Assert.False(SlimeSize.SplitsOnHit(max / 2, max / 2 - 1, max, large)); // already at half
        Assert.False(SlimeSize.SplitsOnHit(max, max / 2, max, SlimeSize.Min)); // too small
    }

    [Fact]
    public void ASplitNeverTakesThePopulationPastTheHardCap()
    {
        var chunks = MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        var camera = FarPlayer();
        var caps = new MobCaps();
        var slimes = new SlimeManager(SlimeType, caps);
        var goblins = new GoblinManager(EntityRegistry.Require("goblin"), caps);
        var goblinBody = new Vector3(14.5f, 1f + Goblin.Height * 0.5f, 2.5f);

        // Room for one child only: the first split makes exactly that one
        var tight = slimes.Spawn(GroundBody(4.5f, 6.5f, SlimeSize.Max), SlimeSize.Max)!;
        var full = slimes.Spawn(GroundBody(9.5f, 6.5f, SlimeSize.Max), SlimeSize.Max)!;
        while (caps.ForcedRoom > 1)
            goblins.Spawn(goblinBody, ammo: 0);
        tight.TakeDamage(ToHalf(tight));
        slimes.Update(Dt, chunks, new DropManager(), camera);
        Assert.Equal(3, slimes.LivingCount);
        Assert.Equal(MobConfig.MobHardCap, caps.Living);

        // At the hard cap a split makes no children at all
        full.TakeDamage(ToHalf(full));
        slimes.Update(Dt, chunks, new DropManager(), camera);
        Assert.Equal(3, slimes.LivingCount);
        Assert.Equal(MobConfig.MobHardCap, caps.Living);
    }
}
