using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.TowerMobs;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Tower;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Tower;

/// <summary>The Skeleton King's manager (<see cref="SkeletonKingManager"/>).</summary>
public sealed class SkeletonKingManagerTests
{
    public SkeletonKingManagerTests() => TestContent.EnsureLoaded();

    private const float Dt = 1f / 60f;
    private const float Leash = 20f;

    private static readonly (int, int) TowerA = (3, -2);
    private static readonly (int, int) TowerB = (7, 5);

    private static EntityType KingType => EntityRegistry.Require(SkeletonKing.EntityName);

    private static ChunkManager StoneFloor() => MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);

    // Feet and body center of a king standing on the y = 0 floor
    private static Vector3 FeetAt(float x, float z) => new(x, 1f, z);
    private static Vector3 CenterAt(Vector3 feet) => feet + new Vector3(0f, MobConfig.SkeletonKingHeight * 0.5f, 0f);

    private static SkeletonKingHome HomeAt(Vector3 feet, (int, int)? tower) => new(tower, feet, Leash);

    private static SkeletonKing SpawnBound(SkeletonKingManager manager, Vector3 feet, (int, int) tower) =>
        manager.Spawn(CenterAt(feet), HomeAt(feet, tower), spawnIn: false)!;

    private static StubTarget PlayerAt(float x, float z, float feetY = 1f) =>
        new(StubTarget.EyeAt(new Vector3(x, feetY, z)));

    [Fact]
    public void OneKingAlivePerTower()
    {
        var manager = new SkeletonKingManager(KingType);
        var feet = FeetAt(8.5f, 8.5f);

        var first = SpawnBound(manager, feet, TowerA);
        Assert.NotNull(first);
        Assert.Null(manager.Spawn(CenterAt(feet), HomeAt(feet, TowerA)));
        Assert.NotNull(manager.Spawn(CenterAt(feet), HomeAt(feet, TowerB)));

        // Killed still holds the tower: no second king rises over a fallen one
        first.TakeDamage(first.Health);
        Assert.Null(manager.Spawn(CenterAt(feet), HomeAt(feet, TowerA)));

        // Unbound kings never claim a tower, so several may stand
        Assert.NotNull(manager.Spawn(CenterAt(feet), SkeletonKingHome.Unbound(feet)));
        Assert.NotNull(manager.Spawn(CenterAt(feet), SkeletonKingHome.Unbound(feet)));

        // Without registered content nothing spawns
        Assert.Null(new SkeletonKingManager(null).Spawn(CenterAt(feet), HomeAt(feet, TowerA)));
    }

    [Fact]
    public void AKillReadsAsKilledBeforeTheNextUpdate()
    {
        var chunks = StoneFloor();
        var manager = new SkeletonKingManager(KingType);
        var drops = new DropManager();
        var feet = FeetAt(8.5f, 8.5f);
        var king = SpawnBound(manager, feet, TowerA);
        // A living unbound king beside it never lends the tower its status
        manager.Spawn(CenterAt(feet), SkeletonKingHome.Unbound(feet), spawnIn: false);
        Assert.Equal(KingStatus.Alive, manager.StatusFor(TowerA));
        Assert.Equal(KingStatus.None, manager.StatusFor(TowerB));

        king.TakeDamage(king.Health);
        Assert.False(king.IsDying);
        Assert.Equal(KingStatus.Killed, manager.StatusFor(TowerA));

        manager.Update(Dt, chunks, drops, [PlayerAt(10.5f, 8.5f)]);
        Assert.True(king.IsDying);
        Assert.Equal(KingStatus.Killed, manager.StatusFor(TowerA));
        Assert.NotEmpty(drops.Drops);
        Assert.Equal(KingStatus.None, manager.StatusFor(TowerB));
    }

    [Fact]
    public void LeavingFadesTheKingWithoutADefeat()
    {
        var chunks = StoneFloor();
        var manager = new SkeletonKingManager(KingType);
        var drops = new DropManager();
        var king = SpawnBound(manager, FeetAt(8.5f, 8.5f), TowerA);
        IMobTarget[] far = [PlayerAt(8.5f + MobConfig.SkeletonKingLeaveRadiusBlocks * 2f, 8.5f)];

        manager.Update(Dt, chunks, drops, far);
        Assert.True(king.IsDying);
        Assert.True(king.Health > 0);
        Assert.Equal(KingStatus.Fading, manager.StatusFor(TowerA));
        Assert.Empty(drops.Drops);

        // Once it has faded the tower is free for a new king
        for (var i = 0; i < (int)(10f / Dt) && manager.Mobs.Count > 0; i++)
        {
            manager.Update(Dt, chunks, drops, far);
            Assert.NotEqual(KingStatus.Killed, manager.StatusFor(TowerA));
        }
        Assert.Equal(KingStatus.None, manager.StatusFor(TowerA));
        Assert.NotNull(SpawnBound(manager, FeetAt(8.5f, 8.5f), TowerA));
    }
}
