using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.Entities.Crawlers;
using VoxelEngine.Entities.Goblins;
using VoxelEngine.Entities.Hazards;
using VoxelEngine.Entities.HellMobs;
using VoxelEngine.Entities.Slimes;
using VoxelEngine.Simulation;
using Xunit;

namespace VoxelEngine.Tests.Entities.Hazards;

/// <summary>
/// A mob that moves by itself keeps out of what would hurt it (<see cref="HazardSteering"/>): it walks round it when a
/// way leads round, waits at the edge when none does, walks straight through what does nothing to it, and climbs out of
/// what it was shoved into.
/// </summary>
public sealed class HazardAvoidanceTests
{
    public HazardAvoidanceTests() => TestContent.EnsureLoaded();

    private const float Dt = 1f / 60f;

    // The strip lies across the straight way from the mob to its target
    private const float FromX = 3.5f, StripMinX = 8f, FarX = 15.5f, Z = 8.5f;

    private static Goblin GoblinAt(float x) =>
        new(EntityRegistry.Require("goblin"), HazardWorld.Standing(x, Z, Goblin.Height), 0, spawnIn: false);

    private static bool InHarm(Mob mob, HazardWorld world) => HarmProbe.Hurts(mob.Footprint, mob.Footprint.Feet, world.Chunks);

    // Runs the mob, with the hazards its manager bills, and calls back after every frame
    private static void Run(Mob mob, Action step, HazardWorld world, float seconds, Func<float, bool> goOn)
    {
        for (var t = 0f; t < seconds && !mob.IsDead; t += Dt)
        {
            step();
            mob.UpdateHazards(Dt, world.Chunks);
            if (!goOn(t)) return;
        }
    }

    [Theory]
    [InlineData("lava")]
    [InlineData("spill")]
    [InlineData("thorns")]
    [InlineData("campfire")]
    public void AWalkerGoesRoundWhatWouldHurtItAndArrivesUnhurt(string hazard)
    {
        var world = new HazardWorld();
        world.Lay(hazard, 8, 9, 4, 12);
        var goblin = GoblinAt(FromX);
        var target = HazardWorld.Somebody(FarX, Z);

        Run(goblin, () => goblin.Update(Dt, world.Chunks, target), world, 20f, _ =>
        {
            Assert.False(InHarm(goblin, world), $"it walked into the {hazard} at {goblin.Position}");
            return goblin.Position.X < 12f;
        });

        Assert.True(goblin.Position.X >= 12f, $"it never got round the {hazard}: {goblin.Position}");
        Assert.Equal(goblin.MaxHealth, goblin.Health);
    }

    [Theory]
    [InlineData("lava")]
    [InlineData("spill")]
    [InlineData("thorns")]
    public void WithNoWayRoundItStandsStillAtTheEdgeFacingItsTarget(string hazard)
    {
        var world = new HazardWorld();
        world.Lay(hazard, 8, 9, HazardWorld.Min, HazardWorld.Max);
        var goblin = GoblinAt(FromX);
        var target = HazardWorld.Somebody(FarX, Z);

        var settled = Vector3.Zero;
        Run(goblin, () => goblin.Update(Dt, world.Chunks, target), world, 12f, t =>
        {
            if (t < 8f) settled = goblin.Position;
            else Assert.True(Vector3.Distance(settled, goblin.Position) < 0.05f, "it paces at the edge");
            return true;
        });

        Assert.InRange(goblin.Position.X, FromX + 1f, StripMinX);
        Assert.Equal(goblin.MaxHealth, goblin.Health);
        Assert.True(MathF.Abs(MathF.IEEERemainder(goblin.Facing + MathF.PI / 2f, MathF.Tau)) < 0.2f, "it looks away from its target");
    }

    [Fact]
    public void WhatStandsFireWalksStraightThroughLavaAndOutOfItAgain()
    {
        var world = new HazardWorld();
        world.Lay("lava", 8, 9, HazardWorld.Min, HazardWorld.Max);
        var brute = new Hellbrute(EntityRegistry.Require("hellbrute"), HazardWorld.Standing(FromX, Z, MobConfig.HellbruteHeight), spawnIn: false);
        var target = HazardWorld.Somebody(FarX, Z);

        Run(brute, () => brute.Update(Dt, world.Chunks, target), world, 60f, _ => brute.Position.X < 11f);

        Assert.True(brute.Position.X >= 11f, $"it never crossed: {brute.Position}");
        Assert.Equal(brute.MaxHealth, brute.Health);
    }

    [Fact]
    public void WaterClosesTheWayOfAMobItHurtsAndOfNoOther()
    {
        var world = new HazardWorld();
        world.Lay("water", 8, 9, HazardWorld.Min, HazardWorld.Max);
        var target = HazardWorld.Somebody(FarX, Z);
        var magmaborn = new Magmaborn(EntityRegistry.Require(Magmaborn.EntityName), HazardWorld.Standing(FromX, Z, MobConfig.CaveMagmabornHeight), 0, spawnIn: false);
        var goblin = GoblinAt(FromX);

        Run(magmaborn, () => magmaborn.Update(Dt, world.Chunks, target), world, 12f, _ => true);
        Run(goblin, () => goblin.Update(Dt, world.Chunks, target), world, 20f, _ => goblin.Position.X < 12f);

        Assert.InRange(magmaborn.Position.X, FromX + 1f, StripMinX);
        Assert.Equal(magmaborn.MaxHealth, magmaborn.Health);
        Assert.True(goblin.Position.X >= 12f, "water stopped a goblin");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OneShovedInClimbsOutAndStaysOut(bool chasing)
    {
        var world = new HazardWorld();
        world.Lay("lava", 8, 13, 4, 12);
        // Its heels just over the edge
        var goblin = GoblinAt(8.4f);
        var target = chasing ? HazardWorld.Somebody(20.5f, Z) : null;

        var outSince = -1f;
        Run(goblin, () => goblin.Update(Dt, world.Chunks, target), world, 6f, t =>
        {
            if (InHarm(goblin, world)) outSince = -1f;
            else if (outSince < 0f) outSince = t;
            return true;
        });

        Assert.False(goblin.IsDead, "it burned to death a step from the edge");
        Assert.True(outSince is >= 0f and < 4f, $"it did not get out for good (out since {outSince} s)");
    }

    [Fact]
    public void ACorneredRunnerTurnsAsideInsteadOfRunningIntoLava()
    {
        var world = new HazardWorld();
        world.Lay("lava", 8, 9, HazardWorld.Min, HazardWorld.Max);
        var goblin = GoblinAt(5.5f);
        goblin.TakeDamage((int)(goblin.MaxHealth * (1f - MobConfig.GoblinFleeHealthShare)) + 1);
        Assert.True(goblin.IsFleeing);
        var health = goblin.Health;
        var hunter = HazardWorld.Somebody(3.5f, Z);

        Run(goblin, () => goblin.Update(Dt, world.Chunks, hunter), world, 3f, _ => true);

        Assert.Equal(health, goblin.Health);
        Assert.True(MathF.Abs(goblin.Position.Z - Z) > 2f, "it froze at the edge");
    }

    [Fact]
    public void ASlimeHopsIntoNoLavaOnItsWay()
    {
        for (var size = SlimeSize.Min; size <= SlimeSize.Max; size++)
        {
            var world = new HazardWorld();
            // Too wide for any hop
            world.Lay("lava", 8, 16, 2, 14);
            var half = Slime.HalfExtentFor(size);
            var slime = new Slime(EntityRegistry.Require("slime"), HazardWorld.Standing(2.5f, Z, half * 2f), size);
            var target = HazardWorld.Somebody(24.5f, Z).Eye;
            Run(slime, () => slime.Update(Dt, world.Chunks, target), world, 30f, _ => true);
            Assert.True(slime.Health == slime.MaxHealth, $"a size {size} slime hopped into the lava");
            Assert.True(slime.Position.X > 3.5f, $"a size {size} slime never set out");
        }
    }

    [Fact]
    public void ACrawlerKeepsOutOfThePoolBetweenItAndItsTarget()
    {
        var world = new HazardWorld();
        world.Lay("lava", 8, 9, 5, 11);
        var type = EntityRegistry.Require("spider");
        var spider = new Spider(type, HazardWorld.Standing(FromX, Z, SpiderConfig.SpiderBodySize), 0, SpiderKind.Regular, spawnIn: false);
        var target = HazardWorld.Somebody(FarX, Z);

        Run(spider, () => spider.Update(Dt, world.Chunks, target), world, 25f, _ => spider.Position.X < 12f);

        Assert.Equal(spider.MaxHealth, spider.Health);
        Assert.True(spider.Position.X >= 12f, $"it never got past the pool: {spider.Position}");
    }

    [Fact]
    public void AFlyerIsKeptOutOfFireAndRisesOverItUnlessItStandsFire()
    {
        var world = new HazardWorld();
        world.Lay("spill", 8, 9, HazardWorld.Min, HazardWorld.Max);
        var goblin = GoblinAt(7.4f);
        var body = goblin.Footprint;
        var east = Vector3.UnitX * 3f;

        var steered = HarmProbe.AvoidInFlight(body, east, 2f, world.Chunks);
        Assert.Equal(0f, steered.X);
        Assert.True(steered.Y > 0f);
        Assert.Equal(-east, HarmProbe.AvoidInFlight(body, -east, 2f, world.Chunks));
        Assert.Equal(east, HarmProbe.AvoidInFlight(body with { Harm = default }, east, 2f, world.Chunks));
    }

    [Fact]
    public void NobodyJumpsIntoAPitOfLavaAfterATargetDownThere()
    {
        var world = new HazardWorld();
        // A plateau eight blocks up, its foot dry on one side and lava on the other
        world.Fill("stone", 0, 6, 0, 15, HazardWorld.FeetY, HazardWorld.FeetY + 7);
        world.Lay("lava", 7, 12, 0, 15);
        var up = new Vector3(6f, HazardWorld.FeetY + 8.02f + Goblin.Height * 0.5f, Z);
        var goblin = new Goblin(EntityRegistry.Require("goblin"), up, 0, spawnIn: false);
        var below = HazardWorld.Somebody(14.5f, Z).Eye;

        Assert.True(goblin.IsLedgeAhead(Vector3.UnitX, 1.5f, world.Chunks, below));
        world.Fill("stone", 7, 12, 0, 15, HazardWorld.FeetY - 2, HazardWorld.FeetY - 1);
        Assert.False(goblin.IsLedgeAhead(Vector3.UnitX, 1.5f, world.Chunks, below));
    }

    [Fact]
    public void AWayRoundIsAlwaysTheSameAndEveryStepOfItIsGoodGround()
    {
        var world = new HazardWorld();
        world.Lay("lava", 7, 9, 5, 12);
        world.Lay("thorns", 6, 6, 12, 13);
        var body = GoblinAt(5.5f).Footprint;
        var first = new List<Vector3>();
        var second = new List<Vector3>();

        Assert.True(HazardSearch.Shared.TryRound(body, Vector3.UnitX, 9f, world.Chunks, first));
        Assert.True(new HazardSearch().TryRound(body, Vector3.UnitX, 9f, world.Chunks, second));

        Assert.Equal(first, second);
        var from = HazardBody.StandingIn(5, HazardWorld.FeetY, 8);
        foreach (var step in first)
        {
            Assert.False(HarmProbe.Hurts(body, step, world.Chunks), $"the way leads through harm at {step}");
            Assert.True(MathF.Abs(step.X - from.X) <= 1f && MathF.Abs(step.Z - from.Z) <= 1f, "the way skips a cell");
            from = step;
        }
        Assert.True(from.X > 9f, "the way ends before the lava does");
    }

    [Fact]
    public void ACrowdSharesTheSearchesOfATick()
    {
        var budget = new HazardBudget();
        var taken = 0;
        while (budget.TryTake()) Assert.True(++taken < 1000, "the budget has no end");
        Assert.True(taken > 0);
        Assert.False(budget.TryTake());
        budget.Refill();
        Assert.True(budget.TryTake());
    }

    [Theory]
    [InlineData("spill")]
    [InlineData("thorns")]
    [InlineData("campfire")]
    public void NoMobIsSpawnedOntoHarmfulGround(string hazard)
    {
        var world = new HazardWorld();
        world.Lay(hazard, 8, 8, 8, 8);
        Assert.False(MobSpawner.TryScanFloor(world.Chunks, 8, HazardWorld.FeetY + 6, 8, 10, out _));
        Assert.True(MobSpawner.TryScanFloor(world.Chunks, 12, HazardWorld.FeetY + 6, 8, 10, out var floor));
        Assert.Equal(HazardWorld.FeetY - 1, floor);
    }
}
