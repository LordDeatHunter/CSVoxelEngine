using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Slimes;
using VoxelEngine.Simulation;
using Xunit;

namespace VoxelEngine.Tests.Entities;

/// <summary>A thrown item that sticks (<c>throwSticks</c>, the javelin) stays where it landed: in terrain until
/// someone comes for it, in a mob until the mob is gone.</summary>
public sealed class StuckDropTests
{
    private const float Step = 1f / 60f;

    private readonly ushort _javelin;

    public StuckDropTests()
    {
        TestContent.EnsureLoaded();
        _javelin = ContentRegistry.RequireItem("javelin").Id;
    }

    // A javelin thrown along +X into a stone cell at x = 4, and the stuck drop it leaves
    private (ChunkManager Chunks, Chunk Center, DropManager Drops, ItemDrop Drop) ThrowIntoWall(float pickupDelay = 0.5f)
    {
        var (chunks, center) = MeshTestWorld.WalledArea();
        center.SetBlockRaw(4, 0, 0, ContentRegistry.RequireBlock("stone").Id, 0);
        var projectile = new ThrownProjectile(_javelin, new Vector3(0.5f, 0.5f, 0.5f), new Vector3(20f, 0f, 0f), 6f, 1f);
        for (var i = 0; i < 120 && projectile.Update(Step, chunks, null, out _); i++) { }
        Assert.True(projectile.Landed);

        var drops = new DropManager();
        var drop = drops.SpawnStuck(_javelin, projectile.Position, projectile.Heading, pickupDelaySeconds: pickupDelay);
        Assert.NotNull(drop);
        return (chunks, center, drops, drop!);
    }

    [Fact]
    public void AJavelinInTheTerrainIsTakenBackOnceItsDelayIsOver()
    {
        var (chunks, _, drops, drop) = ThrowIntoWall(pickupDelay: 0.5f);
        var beside = drop.Position + new Vector3(0f, DropManager.CollectHeightOffset, 1f);

        // Within reach but still inside the delay: it stays in the wall
        for (var i = 0; i < 10; i++) drops.Update(Step, beside, chunks);
        Assert.True(drop.IsStuck);
        Assert.Contains(drop, drops.Drops);

        var taken = false;
        for (var i = 0; i < 300 && !taken; i++)
        {
            drops.Update(Step, beside, chunks);
            taken = drops.Collected.Length > 0;
        }
        Assert.True(taken);
        Assert.Equal(_javelin, drops.Collected[0]);
    }

    [Fact]
    public void RestoredTerrainDropKeepsItsSavedDelayAndHeading()
    {
        var (chunks, _, _, original) = ThrowIntoWall();
        var drops = new DropManager();
        const float savedAge = 0.2f;
        const float savedDelay = 0.5f;
        Assert.True(drops.SpawnRestoredStuck(_javelin, original.Position, original.StuckHeading,
            inBody: false, age: savedAge, pickupDelaySeconds: savedDelay));
        var restored = Assert.Single(drops.Drops);
        Assert.True(restored.IsStuck);
        Assert.Equal(original.Position, restored.Position);
        Assert.Equal(original.StuckHeading, restored.StuckHeading);

        var beside = restored.Position + new Vector3(0f, DropManager.CollectHeightOffset, 1f);
        for (var i = 0; i < 10; i++) drops.Update(Step, beside, chunks);
        Assert.True(restored.IsStuck);
        Assert.False(restored.IsAttracted);

        for (var i = 0; i < 40 && !restored.IsAttracted; i++) drops.Update(Step, beside, chunks);
        Assert.False(restored.IsStuck);
        Assert.True(restored.IsAttracted);
    }

    [Fact]
    public void AJavelinFallsOutOfAMobThatLeftTheWorld()
    {
        var slime = new Slime(EntityRegistry.Require("slime"), new Vector3(3f, 0.5f, 0.5f));
        var drops = new DropManager();
        var drop = drops.SpawnStuck(_javelin, slime.Position, Vector3.UnitX, slime)!;

        drops.ReleaseOrphans([]);

        Assert.False(drop.IsStuck);
    }
}
