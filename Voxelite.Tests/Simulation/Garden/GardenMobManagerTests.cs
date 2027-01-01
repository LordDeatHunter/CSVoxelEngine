using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.GardenMobs;
using VoxelEngine.Simulation.Garden;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Garden;

/// <summary>What brings the Lost Garden's hidden mobs out (a player who can be hurt, near and with nothing between; the
/// room's call; a pack mate; the plant cut away) and what does not, and the garrison's own cap, which takes nothing from
/// the natural spawns.</summary>
public sealed class GardenMobManagerTests
{
    private readonly ChunkManager _chunks;
    private readonly MobCaps _caps = new();
    private readonly GardenMobManager _manager;

    public GardenMobManagerTests()
    {
        TestContent.EnsureLoaded();
        _chunks = MobTestWorld.WideFloor(ContentRegistry.RequireBlock("stone").Id);
        _manager = new GardenMobManager(_chunks, EntityRegistry.TryGet, _caps);
    }

    [Fact]
    public void TheGarrisonStopsAtItsOwnCapAndLeavesTheNaturalSpawnsTheirRoom()
    {
        var raised = 0;
        while (raised < 1000 && _manager.TrySpawn(MossBoar.EntityName, new Vector3(8.5f, 1f, 8.5f))) raised++;
        Assert.Equal(GardenMobConfig.MaxAlive, raised);
        Assert.Equal(raised, _manager.LivingCount);
        Assert.True(raised > MobConfig.MobNaturalCap);
        Assert.True(_caps.AllowsNaturalSpawn);
        Assert.False(_manager.TrySpawn("no_such_mob", new Vector3(8.5f, 1f, 8.5f)));
    }
}
