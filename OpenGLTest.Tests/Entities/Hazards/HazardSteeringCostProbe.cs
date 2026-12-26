using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Goblins;
using VoxelEngine.Entities.Hazards;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.Entities.Hazards;

/// <summary>
/// A MEASUREMENT HARNESS for what keeping out of harm costs (<see cref="HazardSteering"/>), not a regression guard: it
/// prints the look ahead every step pays beside the bare ledge scan it replaced, one search for a way round and one that
/// finds none, and a whole goblin's update per tick on open ground, stopped at a lava strip and on its way round one.
/// Nothing asserts a timing; the numbers are read by a human, as relative figures.
/// </summary>
[Trait("Category", "Probe")]
public sealed class HazardSteeringCostProbe
{
    private const int Mobs = 40;
    private const int Ticks = 1200;
    private const int Calls = 200_000;
    private const float Dt = 1f / 60f;

    private readonly ITestOutputHelper _output;

    public HazardSteeringCostProbe(ITestOutputHelper output)
    {
        _output = output;
        TestContent.EnsureLoaded();
    }

    [Fact]
    public void WhatKeepingOutOfHarmCosts()
    {
        var open = new HazardWorld();
        var strip = new HazardWorld();
        strip.Lay("lava", 8, 9, HazardWorld.Min, HazardWorld.Max);
        var pool = new HazardWorld();
        pool.Lay("lava", 8, 9, 4, 12);
        var body = GoblinAt(6.5f, 8.5f).Footprint;
        var lead = body.HalfWidth + MobConfig.MobLedgeProbeBlocks;
        var path = new List<Vector3>();

        var closed = 0;
        Time("before: the bare ledge scan", Calls, () =>
            closed += LedgeProbe.DropBelow(open.Chunks, body.Feet.X + lead, body.Feet.Y, body.Feet.Z, (int)MobConfig.MobLedgeMaxDropBlocks + 1));
        Time("after: the look ahead", Calls, () => closed += HarmProbe.IsClosed(body, Vector3.UnitX, lead, open.Chunks, null) ? 1 : 0);
        Time("a search that finds a way round", 2000, () => closed += HazardSearch.Shared.TryRound(body, Vector3.UnitX, 9f, pool.Chunks, path) ? 1 : 0);
        Time("a search that finds none", 2000, () => closed += HazardSearch.Shared.TryRound(body, Vector3.UnitX, 9f, strip.Chunks, path) ? 1 : 0);
        Assert.True(closed > 0);

        Crowd("a goblin's update on open ground", open);
        Crowd("a goblin's update stopped at a strip", strip);
        Crowd("a goblin's update round a pool", pool);
    }

    private static Goblin GoblinAt(float x, float z) =>
        new(EntityRegistry.Require("goblin"), HazardWorld.Standing(x, z, Goblin.Height), 0, spawnIn: false);

    private void Crowd(string what, HazardWorld world)
    {
        world.Chunks.HazardSearches = new HazardBudget();
        var target = HazardWorld.Somebody(20.5f, 8.5f);
        var goblins = new Goblin[Mobs];
        for (var i = 0; i < Mobs; i++) goblins[i] = GoblinAt(-8.5f + i % 8, 4.5f + i / 8);
        var clock = Stopwatch.StartNew();
        for (var tick = 0; tick < Ticks; tick++)
        {
            world.Chunks.HazardSearches.Refill();
            foreach (var goblin in goblins) goblin.Update(Dt, world.Chunks, target);
        }
        _output.WriteLine($"{what}: {clock.Elapsed.TotalMicroseconds / (Ticks * Mobs):0.00} us per mob and tick");
    }

    private void Time(string what, int calls, Action call)
    {
        for (var i = 0; i < calls / 10; i++) call();
        var clock = Stopwatch.StartNew();
        for (var i = 0; i < calls; i++) call();
        _output.WriteLine($"{what}: {clock.Elapsed.TotalMicroseconds / calls:0.000} us");
    }
}
