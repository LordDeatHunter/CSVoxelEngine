using System;
using VoxelEngine.Entities;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Caves;
using VoxelEngine.WorldGen.Caves;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Caves;

/// <summary>The cave mobs' manager (<see cref="CaveMobManager"/>).</summary>
public sealed class CaveMobManagerTests
{
    public CaveMobManagerTests() => TestContent.EnsureLoaded();

    private static CaveMobManager NewManager(MobCaps? caps = null) => new(
        EntityRegistry.Require(Shardling.EntityName), EntityRegistry.Require(Sporeling.EntityName),
        EntityRegistry.Require(Magmaborn.EntityName), caps);

    private static CaveBiomeResolver Always(CaveBiome biome) => (_, _, _, _) => biome;

    // Runs the ring spawner long enough to try many spawns around a flying (so harmless) target standing on the
    // cave floor, the cave biome forced to the given one
    private static CaveMobManager SpawnRun(CaveBiome biome, int floor = CaveTestWorld.Floor, int updates = 600,
        MobCaps? caps = null)
    {
        var chunks = CaveTestWorld.Cave(sun: 0, floor);
        var manager = NewManager(caps);
        manager.Biomes = Always(biome);
        var drops = new DropManager();
        IMobTarget[] targets = [new StubTarget(CaveTestWorld.EyeOnFloor(floor)) { IsFlying = true }];
        for (var i = 0; i < updates; i++)
        {
            manager.Update(0.5f, chunks, drops, targets);
            Assert.True(manager.LivingCount <= MobConfig.MobNaturalCap,
                $"{manager.LivingCount} cave mobs passed the natural cap");
        }
        return manager;
    }

    [Fact]
    public void TheRingSpawnerFillsItsCaveUpToTheNaturalCapAndNoFurther()
    {
        var manager = SpawnRun(CaveBiome.Crystal, updates: 800);
        Assert.True(manager.LivingCount > 0, "nothing spawned in a crystal cave");
        foreach (var mob in manager.Mobs)
        {
            Assert.IsType<Shardling>(mob);
            var feet = MathUtils.FloorToInt(mob.Feet.Y + 0.01f);
            Assert.InRange(feet, CaveTestWorld.Floor + 1, CaveTestWorld.Floor + 3);
        }
    }

    [Theory]
    [InlineData(CaveBiome.Crystal, typeof(Shardling))]
    [InlineData(CaveBiome.Fungal, typeof(Sporeling))]
    [InlineData(CaveBiome.MagmaDeep, typeof(Magmaborn))]
    public void EachSubBiomeSpawnsOnlyItsOwnKind(CaveBiome biome, Type kind)
    {
        var manager = SpawnRun(biome, updates: 200);
        Assert.NotEmpty(manager.Mobs);
        Assert.All(manager.Mobs, mob => Assert.IsType(kind, mob));
    }
}
