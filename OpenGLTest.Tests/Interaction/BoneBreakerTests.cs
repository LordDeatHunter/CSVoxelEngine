using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Goblins;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>
/// The Bone-Breaker Blade (PR-8): a dagger-like slice that matches the iron sword by damage per
/// second while hitting less per swing, and the spikes its shrapnel leaves: one that comes down stays stuck in the
/// ground, hurts a mob walking through it at most once per cooldown, breaks once worn out and crumbles in time.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class BoneBreakerTests : IDisposable
{
    private SupportTestWorld? _world;

    public BoneBreakerTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
    }

    public void Dispose() => _world?.Dispose();

    private static Item Blade => ContentRegistry.RequireItem("bone_breaker_blade");
    private static Item SilverSword => ContentRegistry.RequireItem("silver_sword");

    [Fact]
    public void ItMatchesTheSilverSwordByDamagePerSecondButHitsLessPerSwing()
    {
        // The King's prize is one step up the ladder from the tower: the zone after it is made for bronze, and silver
        // is the step above that, never iron's
        Assert.Equal(AttackPattern.Slice, Blade.Attack);
        var blade = WeaponPace.DamagePerSecond(Blade);
        var silver = WeaponPace.DamagePerSecond(SilverSword);
        Assert.InRange(blade / silver, 0.9f, 1.1f);
        Assert.True(WeaponPace.AverageHit(Blade) < WeaponPace.AverageHit(SilverSword));
    }

    [Fact]
    public void ASpikeHurtsAMobWalkingThroughItOncePerCooldownAndWearsOut()
    {
        _world = new SupportTestWorld();
        var (x, y, z) = (6, _world.Top + 1, 6);
        _world.Load(x, y, z);
        var spikes = _world.World.Shrapnel.Spikes;
        // A fragment that ran out of life over the ground comes down on it
        spikes.Plant(new Vector3(x + 0.5f, y + 1.5f, z + 0.5f), Vector3.UnitX, landed: false, striker: null);
        Assert.Equal(1, spikes.Count);
        Assert.Contains(_world.World.Drops, d => d.BlockId == ContentRegistry.RequireItem("bone").Id);

        // A goblin standing on the spike's cell
        var mob = new Goblin(EntityRegistry.Require("goblin"), new Vector3(x + 0.5f, y + Goblin.Height * 0.5f, z + 0.5f),
            ammo: 0, spawnIn: false);
        var full = mob.Health;
        spikes.Update(0.01f, [mob]);
        var once = mob.Health;
        Assert.True(once < full);
        spikes.Update(0.01f, [mob]);
        Assert.Equal(once, mob.Health);

        // Kept on it, it wears out and is gone with its drop
        for (var t = 0f; t < 60f && spikes.Count > 0; t += 0.1f)
            spikes.Update(0.1f, [mob]);
        Assert.Equal(0, spikes.Count);
        Assert.DoesNotContain(_world.World.Drops, d => d.BlockId == ContentRegistry.RequireItem("bone").Id);
    }
}
