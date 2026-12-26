using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Items;
using VoxelEngine.Particles;
using VoxelEngine.Simulation;
using VoxelEngine.Status;
using Xunit;

namespace VoxelEngine.Tests.Entities.Wildlife;

/// <summary>
/// The fire wisp, driven headless: it keeps to the ground around its home whoever it is after, casts its firebolt
/// only at somebody who steps onto that ground, burns whom the bolt touches, and leaves a friend of the wisps alone
/// until it is hurt.
/// </summary>
public sealed class FireWispTests
{
    public FireWispTests() => TestContent.EnsureLoaded();

    private const float Dt = 1f / 60f;
    private static readonly Vector3 HomeFeet = new(8f, 1f, 8f);

    private static StubTarget PlayerAt(float fromHome, bool friend = false) =>
        new(StubTarget.EyeAt(HomeFeet + new Vector3(fromHome, 0f, 0f)))
        {
            Effects = new StatusEffectSet(),
            IsWispFriend = friend,
        };

    private static (WildlifeManager Manager, FireWisp Wisp, ChunkManager Chunks) NewWisp()
    {
        var chunks = MobTestWorld.WideFloor(ContentRegistry.RequireBlock("stone").Id);
        var manager = new WildlifeManager(WildlifeSpecies.Names.Select(EntityRegistry.Require));
        var center = HomeFeet + new Vector3(0f, WildlifeConfig.WispHoverMinBlocks + WildlifeConfig.WispHeight * 0.5f, 0f);
        var wisp = Assert.IsType<FireWisp>(manager.Spawn(FireWisp.EntityName, center, spawnIn: false));
        return (manager, wisp, chunks);
    }

    private static bool RunUntil(WildlifeManager manager, ChunkManager chunks, IReadOnlyList<IMobTarget> targets,
        float seconds, Func<bool> done)
    {
        var drops = new DropManager();
        for (var t = 0f; t < seconds; t += Dt)
        {
            manager.Update(Dt, chunks, drops, targets);
            if (done()) return true;
        }
        return false;
    }

    private static float FromHome(FireWisp wisp) =>
        Vector2.Distance(new Vector2(wisp.Position.X, wisp.Position.Z), new Vector2(wisp.Home.X, wisp.Home.Z));

    [Fact]
    public void TheLeashKeepsAPointInsideItsRadiusAndLeavesANearOneAlone()
    {
        var home = new Vector3(3f, 20f, -4f);
        foreach (var offset in new[] { new Vector3(1f, 5f, 0.5f), new Vector3(40f, -3f, 9f), new Vector3(-7f, 0f, -70f) })
        {
            var leashed = FireWisp.Leash(home, home + offset, 6f);
            var flat = new Vector2(leashed.X - home.X, leashed.Z - home.Z).Length();
            Assert.True(flat <= 6f + 1e-3f);
            Assert.Equal(home.Y + offset.Y, leashed.Y, 3);
            if (new Vector2(offset.X, offset.Z).Length() <= 6f) Assert.Equal(home + offset, leashed);
            // Pulled back along the same heading
            else Assert.True(Vector2.Dot(Vector2.Normalize(new Vector2(offset.X, offset.Z)),
                Vector2.Normalize(new Vector2(leashed.X - home.X, leashed.Z - home.Z))) > 0.999f);
        }
    }

    [Fact]
    public void ItNeverStraysPastItsLeashRoamingOrAfterAnIntruderThatCirclesIt()
    {
        var (manager, wisp, chunks) = NewWisp();
        // The margin is the body's own drift past a goal on the leash's edge
        var limit = WildlifeConfig.WispLeashRadiusBlocks + 1f;

        var bystander = PlayerAt(WildlifeConfig.WispGuardRangeBlocks * 4f);
        RunUntil(manager, chunks, [bystander], 30f, () =>
        {
            Assert.True(FromHome(wisp) <= limit, "it roamed off");
            return false;
        });

        var intruder = PlayerAt(WildlifeConfig.WispGuardRangeBlocks * 0.95f);
        var clock = 0f;
        RunUntil(manager, chunks, [intruder], 30f, () =>
        {
            clock += Dt;
            var radius = WildlifeConfig.WispGuardRangeBlocks * 0.95f;
            intruder.Eye = StubTarget.EyeAt(HomeFeet + new Vector3(MathF.Cos(clock) * radius, 0f, MathF.Sin(clock) * radius));
            Assert.True(FromHome(wisp) <= limit, "it left its ground for an intruder");
            return false;
        });
    }

    [Fact]
    public void ItBurnsAnIntruderOnItsGroundWithAFirebolt()
    {
        var (manager, wisp, chunks) = NewWisp();
        var intruder = PlayerAt(WildlifeConfig.WispGuardRangeBlocks * 0.5f);
        var bolts = false;
        Assert.True(RunUntil(manager, chunks, [intruder], 15f, () =>
        {
            bolts |= manager.Firebolts.Count > 0;
            return intruder.DamageTaken > 0;
        }), "no firebolt ever reached the intruder");
        Assert.True(bolts, "the damage did not come from a firebolt in flight");
        Assert.True(wisp.AttackCount > 0);
        Assert.True(intruder.Effects!.IsActive(StatusEffectRegistry.Require(FireSalamander.BurningEffect)));
    }

    [Fact]
    public void SomebodyBeyondItsGroundIsNeverCastAt()
    {
        var (manager, wisp, chunks) = NewWisp();
        var passerBy = PlayerAt(WildlifeConfig.WispGuardRangeBlocks * 1.3f);
        RunUntil(manager, chunks, [passerBy], 12f, () => false);
        Assert.Equal(0, wisp.AttackCount);
        Assert.Equal(0, passerBy.DamageTaken);
    }

    [Fact]
    public void AFriendOfTheWispsIsLeftAloneUntilAWispIsHurt()
    {
        var (manager, wisp, chunks) = NewWisp();
        var friend = PlayerAt(WildlifeConfig.WispGuardRangeBlocks * 0.5f, friend: true);
        RunUntil(manager, chunks, [friend], 12f, () => false);
        Assert.Equal(0, wisp.AttackCount);
        Assert.Equal(0, friend.DamageTaken);

        wisp.TakeDamage(1);
        Assert.True(wisp.IsProvoked);
        Assert.True(RunUntil(manager, chunks, [friend], 15f, () => friend.DamageTaken > 0),
            "a hurt wisp kept the truce");
    }

    [Fact]
    public void SomeCraftableGearMakesItsWearerAFriendOfTheWisps()
    {
        var charms = ItemRegistry.All.OfType<GearItem>().Where(g => g.Info.Abilities.HasFlag(GearAbility.WispFriend)).ToList();
        Assert.NotEmpty(charms);
        Assert.Contains(charms, charm => ContentRegistry.Recipes.Any(recipe => recipe.ResultId == charm.Id));
    }

    [Fact]
    public void TheBoltItemLeavesATrailAndABadTrailRefusesItsItem()
    {
        Assert.NotEmpty(ContentRegistry.RequireItem(FireWisp.BoltItemName).FlightTrail);
        Assert.Null(ItemLoader.ParseFlightTrail(null, "items/x.json"));
        Assert.Equal(new ParticleLook[] { FireParticleKind.Flame, FireParticleKind.Ember },
            ItemLoader.ParseFlightTrail(["flame", "Ember"], "items/x.json"));
        foreach (var bad in new[] { Array.Empty<string>(), ["sparkle"], ["flame", "flame"], ["3"] })
        {
            var error = Assert.Throws<InvalidOperationException>(() => ItemLoader.ParseFlightTrail(bad, "items/x.json"));
            Assert.Contains("items/x.json", error.Message);
        }
    }
}
