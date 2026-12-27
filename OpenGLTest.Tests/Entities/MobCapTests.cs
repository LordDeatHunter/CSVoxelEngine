using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Goblins;
using VoxelEngine.Entities.Slimes;
using VoxelEngine.Player;
using VoxelEngine.Simulation;
using Xunit;

namespace VoxelEngine.Tests.Entities;

/// <summary>The two global mob caps (<see cref="MobCaps"/>).</summary>
public sealed class MobCapTests
{
    public MobCapTests() => TestContent.EnsureLoaded();

    private static readonly Vector3 SlimeBody = new(0.5f, 1f + Slime.HalfExtent, 0.5f);
    private static readonly Vector3 GoblinBody = new(0.5f, 1f + Goblin.Height * 0.5f, 0.5f);

    private static (MobCaps caps, SlimeManager slimes, GoblinManager goblins) SharedManagers()
    {
        var caps = new MobCaps();
        return (caps, new SlimeManager(EntityRegistry.Require("slime"), caps),
            new GoblinManager(EntityRegistry.Require("goblin"), caps));
    }

    private static Camera HighCamera()
    {
        var camera = new Camera(null, null);
        camera.TestTeleport(new Vector3(0.5f, 100f, 0.5f), yaw: 0f, pitch: 0f);
        return camera;
    }

    // Runs the slimes' ring spawner through enough intervals that it would surely have placed one
    // on the surface world had the cap allowed it.
    private static void RunSlimeRing(SlimeManager slimes, ChunkManager surface, Camera camera, int intervals = 40)
    {
        var drops = new DropManager();
        for (var i = 0; i < intervals && slimes.Slimes.Count == 0; i++)
            slimes.Update(MobConfig.SlimeSpawnIntervalSeconds + 0.01f, surface, drops, camera, night: 1f);
    }

    [Fact]
    public void ThePlainManagersCountEachOtherAgainstTheNaturalCap()
    {
        var (caps, slimes, goblins) = SharedManagers();
        // Goblins alone fill the natural cap, so the slimes' ring finds no room either
        for (var i = 0; i < MobConfig.MobNaturalCap; i++)
            Assert.NotNull(goblins.Spawn(GoblinBody, ammo: 0));

        Assert.False(caps.AllowsNaturalSpawn);
        RunSlimeRing(slimes, MobTestWorld.Surface(), HighCamera());
        Assert.Empty(slimes.Slimes);
    }

    [Fact]
    public void AForcedSpawnPassesTheNaturalCapButNoKindPassesTheHardCap()
    {
        var (caps, slimes, goblins) = SharedManagers();
        for (var i = 0; i < MobConfig.MobNaturalCap; i++)
            slimes.Spawn(SlimeBody);

        Assert.NotNull(goblins.Spawn(GoblinBody, ammo: 0));
        Assert.True(caps.Living > MobConfig.MobNaturalCap);

        // Fill the rest with both kinds in turn
        for (var i = 0; i < 2 * MobConfig.MobHardCap && caps.ForcedRoom > 0; i++)
        {
            if (i % 2 == 0) slimes.Spawn(SlimeBody);
            else goblins.Spawn(GoblinBody, ammo: 0);
        }

        Assert.Equal(MobConfig.MobHardCap, slimes.LivingCount + goblins.LivingCount);
        Assert.Null(slimes.Spawn(SlimeBody));
        Assert.Null(goblins.Spawn(GoblinBody, ammo: 0));
        Assert.Equal(MobConfig.MobHardCap, caps.Living);

        // One death frees exactly one place, for whichever kind takes it
        slimes.Slimes[0].BeginDying();
        Assert.NotNull(goblins.Spawn(GoblinBody, ammo: 0));
        Assert.Null(slimes.Spawn(SlimeBody));
        Assert.Equal(MobConfig.MobHardCap, caps.Living);
    }
}
