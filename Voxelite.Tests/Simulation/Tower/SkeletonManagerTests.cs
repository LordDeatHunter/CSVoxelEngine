using System.Linq;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.TowerMobs;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Tower;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Tower;

/// <summary>The skeleton manager (<see cref="SkeletonManager"/>).</summary>
public sealed class SkeletonManagerTests
{
    public SkeletonManagerTests() => TestContent.EnsureLoaded();

    private const float Dt = 1f / 60f;

    private static EntityType Type => EntityRegistry.Require(Skeleton.EntityName);

    private static ChunkManager StoneFloor() => MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);

    // Body center of a skeleton standing on the y = 0 floor
    private static Vector3 OnFloor(float x, float z) => new(x, 1f + MobConfig.SkeletonHeight * 0.5f, z);

    private static StubTarget PlayerAt(float x, float z) => new(StubTarget.EyeAt(new Vector3(x, 1f, z)));

    [Fact]
    public void ABoundSkeletonThatDespawnsIsReportedAndAnUnboundOneIsNot()
    {
        var chunks = StoneFloor();
        var manager = new SkeletonManager(Type);
        var drops = new DropManager();
        var floor = new TowerFloorRef(3, -2, 1);
        var bound = manager.Spawn(OnFloor(4.5f, 8.5f), spawnIn: false)!;
        bound.Floor = floor;
        var unbound = manager.Spawn(OnFloor(12.5f, 8.5f), spawnIn: false)!;
        IMobTarget[] far = [PlayerAt(8.5f + MobConfig.SkeletonDespawnRadiusBlocks * 2f, 8.5f)];

        manager.Update(Dt, chunks, drops, far);
        Assert.True(bound.IsDying);
        Assert.True(unbound.IsDying);

        var released = new List<OwedSkeleton>();
        manager.TakeReleased(released);
        Assert.Equal([floor], released.Select(o => o.Floor));

        // Taking clears the report
        released.Clear();
        manager.TakeReleased(released);
        Assert.Empty(released);
    }

    [Fact]
    public void ReleasingABoundSkeletonReportsItOnce()
    {
        var chunks = StoneFloor();
        var manager = new SkeletonManager(Type);
        var drops = new DropManager();
        var floor = new TowerFloorRef(0, 0, 2);
        var skeleton = manager.Spawn(OnFloor(8.5f, 8.5f), spawnIn: false)!;
        skeleton.Floor = floor;

        manager.Release(skeleton);
        Assert.True(skeleton.IsDying);
        manager.Release(skeleton);
        // Now far from every target too: a dying skeleton never despawns a second time
        manager.Update(Dt, chunks, drops, [PlayerAt(8.5f + MobConfig.SkeletonDespawnRadiusBlocks * 2f, 8.5f)]);

        var released = new List<OwedSkeleton>();
        manager.TakeReleased(released);
        Assert.Equal([floor], released.Select(o => o.Floor));

        // An unbound skeleton released reports nothing
        var unbound = manager.Spawn(OnFloor(8.5f, 8.5f), spawnIn: false)!;
        manager.Release(unbound);
        released.Clear();
        manager.TakeReleased(released);
        Assert.Empty(released);
    }
}
