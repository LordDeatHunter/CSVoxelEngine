using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Goblins;
using VoxelEngine.Entities.Slimes;
using VoxelEngine.Simulation;
using Xunit;

namespace VoxelEngine.Tests.Entities;

/// <summary>The entity save-restore seams.</summary>
public sealed class EntityRestoreTests
{
    public EntityRestoreTests() => TestContent.EnsureLoaded();

    [Fact]
    public void MobRestoreRoundTripsAndClamps()
    {
        var slimes = new SlimeManager(EntityRegistry.Require("slime"));
        var slime = slimes.Spawn(new Vector3(2.5f, 1f + Slime.HalfExtent, 2.5f));
        var max = slime.Type.MaxHealth;
        var facing = 1.75f;
        var velocity = new Vector3(0.5f, -1.25f, 2f);

        slime.RestoreState(max - 1, facing, velocity);
        Assert.Equal(max - 1, slime.Health);
        Assert.Equal(facing, slime.Facing);
        Assert.Equal(velocity, slime.Velocity);

        // Never above the kind's pool, even when the save predates a retuned hp
        slime.RestoreState(max * 4, facing, velocity);
        Assert.Equal(max, slime.Health);

        // Never dead on arrival
        slime.RestoreState(0, facing, velocity);
        Assert.True(slime.Health >= 1);
        Assert.False(slime.IsDead);

        // A larger slime's pool is its own: a saved health above the kind's base pool survives, and
        // the clamp is the size's pool
        var large = slimes.Spawn(new Vector3(4.5f, 1f + Slime.HalfExtentFor(SlimeSize.Max), 4.5f), SlimeSize.Max)!;
        Assert.True(large.MaxHealth > max);
        large.RestoreState(max + 1, facing, velocity);
        Assert.Equal(max + 1, large.Health);
        large.RestoreState(large.MaxHealth * 4, facing, velocity);
        Assert.Equal(large.MaxHealth, large.Health);

        var goblins = new GoblinManager(EntityRegistry.Require("goblin"));
        var goblin = goblins.Spawn(new Vector3(6.5f, 1f + Goblin.Height * 0.5f, 6.5f), ammo: 5);
        var goblinHealth = goblin.Type.MaxHealth - 1;
        var goblinFacing = -0.5f;
        var goblinVelocity = new Vector3(-1f, 0f, 0.25f);

        goblin.RestoreState(goblinHealth, goblinFacing, goblinVelocity);
        Assert.Equal(5, goblin.Ammo);
        Assert.Equal(goblinHealth, goblin.Health);
        Assert.Equal(goblinFacing, goblin.Facing);
        Assert.Equal(goblinVelocity, goblin.Velocity);
    }

    [Fact]
    public void RestoredDropKeepsItsMotionAndAge()
    {
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var drops = new DropManager();
        var position = new Vector3(3.25f, 12.5f, -4.75f);
        var velocity = new Vector3(0.5f, 2f, -0.25f);

        Assert.True(drops.SpawnRestored(stone, position, velocity, age: 2.5f));
        Assert.Single(drops.Drops);
        Assert.Equal(position, drops.Drops[0].Position);
        Assert.Equal(velocity, drops.Drops[0].Velocity);
        Assert.Equal(2.5f, drops.Drops[0].Age);

        Assert.False(drops.SpawnRestored(0, position, velocity, age: 0f));
        Assert.Single(drops.Drops);
    }
}
