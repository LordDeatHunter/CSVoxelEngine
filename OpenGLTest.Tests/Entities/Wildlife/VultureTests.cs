using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Simulation;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Entities.Wildlife;

/// <summary>
/// The vulture (<see cref="Vulture"/>), the desert's scavenger: it comes by day, leaves a healthy player alone, only
/// circles over a weakened one, stoops at one who is badly hurt, turns on whoever hit it, and what draws it to the
/// ground is carrion: a kill (never a mob that merely faded), which it lands by, feeds on and eats up, taking wing
/// when a healthy player walks up.
/// </summary>
public sealed class VultureTests
{
    public VultureTests() => TestContent.EnsureLoaded();

    private const float Dt = 1f / 60f;

    private static WildlifeManager NewManager() => new(WildlifeSpecies.Names.Select(EntityRegistry.Require));

    private static ChunkManager Sand() => MobTestWorld.WideFloor(ContentRegistry.RequireBlock("sand").Id);

    private static Vulture Aloft(WildlifeManager manager, float x, float z, float height = 8f) =>
        Assert.IsType<Vulture>(manager.Spawn(Vulture.EntityName, new Vector3(x, 1f + height, z), spawnIn: false));

    private static StubTarget PlayerAt(float x, float z, float health = 1f) =>
        new(StubTarget.EyeAt(new Vector3(x, 1f, z))) { HealthFraction = health };

    // Runs the world until done says so or the time is up; true when it did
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

    [Fact]
    public void ItArrivesInTheDesertByDayOnly()
    {
        var rule = Assert.Single(WildlifeSpawnRules.All, r => r.Kind == WildlifeKind.Vulture);
        Assert.True(rule.LivesIn(Biome.Desert, nearWater: false, night: 0f));
        Assert.False(rule.LivesIn(Biome.Desert, nearWater: false, night: 1f));
        Assert.False(rule.LivesIn(Biome.Forest, nearWater: false, night: 0f));
        // It is not a creature of the hours that fades at dusk: it roosts through the night
        Assert.Equal(CritterHours.Any, WildlifeSpecies.HoursOf(WildlifeKind.Vulture));
    }

    [Fact]
    public void AHealthyPlayerIsNeitherPreyNorWatchedAndABadlyHurtOneIsBoth()
    {
        var manager = NewManager();
        var vulture = Aloft(manager, 8f, 8f);
        var healthy = PlayerAt(10f, 8f);
        var weak = PlayerAt(10f, 8f, (VultureConfig.WatchHealthFraction + VultureConfig.DiveHealthFraction) * 0.5f);
        var dying = PlayerAt(10f, 8f, VultureConfig.DiveHealthFraction * 0.5f);

        Assert.False(vulture.Heeds([healthy]));
        Assert.False(vulture.Heeds([weak]));
        Assert.True(vulture.Heeds([dying]));
        Assert.False(Vulture.IsWatched(healthy.HealthFraction));
        Assert.True(Vulture.IsWatched(weak.HealthFraction));
        Assert.True(Vulture.IsWatched(dying.HealthFraction), "whoever is prey is watched too");

        // An immune one (flying in creative) is nobody's prey however hurt
        dying.IsFlying = true;
        Assert.False(vulture.Heeds([dying]));
    }

    [Fact]
    public void ItNeverStrikesAHealthyPlayerHoweverLongTheyStand()
    {
        var chunks = Sand();
        var manager = NewManager();
        var vulture = Aloft(manager, 8f, 8f);
        var player = PlayerAt(10f, 10f);

        RunUntil(manager, chunks, [player], 30f, () => false);
        Assert.Equal(0, player.DamageTaken);
        Assert.False(vulture.IsDiving);
    }

    [Fact]
    public void ItCirclesOverAWeakenedPlayerWithoutStriking()
    {
        var chunks = Sand();
        var manager = NewManager();
        var vulture = Aloft(manager, 0f, 8f);
        var player = PlayerAt(16f, 8f, (VultureConfig.WatchHealthFraction + VultureConfig.DiveHealthFraction) * 0.5f);

        Assert.True(RunUntil(manager, chunks, [player], 30f, () => vulture.IsCircling
            && Vector2.Distance(new Vector2(vulture.Position.X, vulture.Position.Z), new Vector2(16f, 8f))
            < VultureConfig.CircleRadiusBlocks * 1.6f), "it should come and wheel over the weakened player");
        RunUntil(manager, chunks, [player], 10f, () => false);
        Assert.Equal(0, player.DamageTaken);
        Assert.False(vulture.IsPerched, "it waits in the air");
    }

    [Fact]
    public void ItStoopsAtABadlyHurtPlayerAndItsTalonsLand()
    {
        var chunks = Sand();
        var manager = NewManager();
        var vulture = Aloft(manager, 4f, 8f);
        var player = PlayerAt(12f, 8f, VultureConfig.DiveHealthFraction * 0.5f);

        var dived = false;
        Assert.True(RunUntil(manager, chunks, [player], 40f, () =>
        {
            dived |= vulture.IsDiving;
            return player.DamageTaken > 0;
        }), "a badly hurt player should be struck");
        Assert.True(dived, "the blow should come at the end of a dive");
    }

    [Fact]
    public void HitItTurnsOnAHealthyPlayerUntilItsAngerCools()
    {
        var chunks = Sand();
        var manager = NewManager();
        var vulture = Aloft(manager, 8f, 8f);
        var player = PlayerAt(11f, 8f);

        vulture.TakeDamage(1);
        Assert.True(vulture.IsProvoked);
        Assert.True(vulture.Heeds([player]));
        Assert.False(vulture.Ignores(player));
        Assert.True(RunUntil(manager, chunks, [player], 40f, () => player.DamageTaken > 0),
            "it should defend itself against the one who hit it");

        // Left alone long enough it forgets
        var away = PlayerAt(11f + VultureConfig.AngerRangeBlocks * 4f, 8f);
        RunUntil(manager, chunks, [away], VultureConfig.AngerSeconds + 1f, () => false);
        Assert.False(vulture.IsProvoked);
        Assert.False(vulture.Heeds([player]));
    }

    [Fact]
    public void AKillLeavesCarrionButAMobThatFadesLeavesNone()
    {
        var chunks = Sand();
        var manager = NewManager();
        var boar = manager.Spawn(Boar.EntityName, new Vector3(8f, 1.5f, 8f), spawnIn: false)!;
        var faded = manager.Spawn(Boar.EntityName, new Vector3(-20f, 1.5f, -20f), spawnIn: false)!;
        var far = PlayerAt(40f, 40f);

        faded.BeginDying();
        RunUntil(manager, chunks, [far], Dt * 3, () => false);
        Assert.Equal(0, manager.Scavenging.Count);

        boar.TakeDamage(boar.Health);
        RunUntil(manager, chunks, [far], 0.5f, () => false);
        Assert.Equal(1, manager.Scavenging.Count);
        Assert.True(manager.Scavenging.BitesNear(boar.Position) > 0);
    }

    [Fact]
    public void CarrionDrawsItDownToFeedUntilNothingIsLeft()
    {
        var chunks = Sand();
        var manager = NewManager();
        var vulture = Aloft(manager, 2f, 8f);
        var meat = new Vector3(14f, 1f, 8f);
        var far = PlayerAt(-40f, -40f);
        manager.Scavenging.Leave(meat);
        var whole = manager.Scavenging.BitesNear(meat);

        Assert.True(RunUntil(manager, chunks, [far], 90f, () => vulture.AtCarrion), "it should land and hop to the carrion");
        Assert.True(RunUntil(manager, chunks, [far], 30f, () => manager.Scavenging.BitesNear(meat) < whole),
            "standing at it, it should feed");
        Assert.True(vulture.IsPerched);

        Assert.True(RunUntil(manager, chunks, [far], 240f, () => manager.Scavenging.Count == 0), "the carrion should be eaten up");
        RunUntil(manager, chunks, [far], Dt * 2, () => false);
        Assert.Null(vulture.Carrion);
    }

    [Fact]
    public void AHealthyPlayerWalkingUpSendsAFeedingVultureIntoTheAir()
    {
        var chunks = Sand();
        var manager = NewManager();
        var vulture = Aloft(manager, 6f, 8f);
        var meat = new Vector3(14f, 1f, 8f);
        var player = PlayerAt(-40f, -40f);
        manager.Scavenging.Leave(meat);
        Assert.True(RunUntil(manager, chunks, [player], 90f, () => vulture.AtCarrion));

        player.Eye = StubTarget.EyeAt(new Vector3(vulture.Position.X + VultureConfig.ShyRangeBlocks * 0.5f, 1f, vulture.Position.Z));
        Assert.True(RunUntil(manager, chunks, [player], 5f, () => !vulture.IsPerched), "it should take wing");
        Assert.Equal(0, player.DamageTaken);
    }

    [Fact]
    public void AMirrorIsToldTheDiveAndTheCircleByThePosture()
    {
        var manager = NewManager();
        var mirror = Aloft(manager, 8f, 8f);

        mirror.MirrorNetPosture(mirror.PostureShowing(Vulture.DiveClip));
        Assert.True(mirror.IsDiving);
        Assert.False(mirror.IsPerched);
        mirror.MirrorNetPosture(mirror.PostureShowing(Vulture.GlideTurnClip));
        Assert.True(mirror.IsCircling);
        Assert.False(mirror.IsDiving);
        mirror.MirrorNetPosture(mirror.PostureShowing(EntityAnimator.IdleClip));
        Assert.True(mirror.IsPerched);
    }
}
