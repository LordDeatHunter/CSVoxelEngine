using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Crawlers;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Simulation.SpawnBoosts;
using Xunit;

namespace VoxelEngine.Tests.Simulation.SpawnBoosts;

/// <summary>
/// The spawn boost rules (<see cref="SpawnBoostTable"/>, <see cref="SpawnBoostClock"/>): a boost's turns come round only
/// for a player standing in its place, each player judged by their own, never for an immune one or with natural spawning
/// off, and never once its headroom round the player is full; every row names real, non-critter kinds that exactly one
/// manager runs.
/// </summary>
public sealed class SpawnBoostClockTests
{
    public SpawnBoostClockTests() => TestContent.EnsureLoaded();

    private const float Dt = 1f / 20f;

    private static readonly SpawnBoostRule Shore = SpawnBoostTable.Rules.First(r => r.Boosts(Fish.CodName));

    // How many turns of the rule come round for each target over the seconds
    private static Dictionary<IMobTarget, int> Run(SpawnBoostClock clock, IReadOnlyList<IMobTarget> targets,
        float seconds, System.Func<IMobTarget, SpawnPlace> judge, int living = 0, bool allowed = true)
    {
        var turns = targets.ToDictionary(t => t, _ => 0);
        var due = new List<(IMobTarget Target, SpawnBoostRule Rule)>();
        for (var t = 0f; t < seconds; t += Dt)
        {
            clock.Tick(Dt, targets, allowed, judge, (_, _) => living, due);
            foreach (var (target, _) in due) turns[target]++;
        }
        return turns;
    }

    [Fact]
    public void EveryRowBoostsRealKindsThatExactlyOneManagerRunsAndNoCritter()
    {
        var wildlife = SpawnBoostTable.RulesFor(name => WildlifeSpecies.KindOf(name) != null);
        var caves = SpawnBoostTable.RulesFor(name => Spider.KindOf(name) != null);
        Assert.Equal(SpawnBoostTable.Rules.Length, wildlife.Length + caves.Length);
        Assert.Empty(wildlife.Intersect(caves));

        foreach (var rule in SpawnBoostTable.Rules)
        {
            Assert.NotEqual(SpawnPlace.None, rule.Places);
            Assert.True(rule.Headroom > 0 && rule.IntervalSeconds > 0f, "a boost that never spawns");
            Assert.True(rule.SpawnMaxRadiusBlocks > rule.SpawnMinRadiusBlocks && rule.GroupMax >= rule.GroupMin);
            foreach (var kind in rule.Kinds)
            {
                EntityRegistry.Require(kind);
                if (WildlifeSpecies.KindOf(kind) is { } species)
                    Assert.False(WildlifeSpecies.IsCritter(species), $"{kind} is a critter, which has its own budget");
            }
        }
    }

    [Fact]
    public void ABoostComesRoundOnlyWhileThePlayerStandsInItsPlace()
    {
        var clock = new SpawnBoostClock([Shore]);
        var player = new StubTarget(Vector3.Zero);

        var away = Run(clock, [player], 60f, _ => SpawnPlace.SpiderDen);
        Assert.Equal(0, away[player]);

        var there = Run(clock, [player], 60f, _ => SpawnPlace.Shore);
        Assert.InRange(there[player], (int)(60f / Shore.IntervalSeconds) - 2, (int)(60f / Shore.IntervalSeconds) + 1);
        var atSea = Run(clock, [player], 60f, _ => SpawnPlace.Ocean);
        Assert.Equal(there[player], atSea[player], 1f);
    }

    [Fact]
    public void EachPlayerIsBoostedByTheirOwnPlace()
    {
        var clock = new SpawnBoostClock([Shore]);
        var swimmer = new StubTarget(new Vector3(0f, 0f, 0f));
        var miner = new StubTarget(new Vector3(500f, -40f, 0f));

        var turns = Run(clock, [swimmer, miner], 30f, t => t == swimmer ? SpawnPlace.Shore : SpawnPlace.None);
        Assert.True(turns[swimmer] > 0);
        Assert.Equal(0, turns[miner]);
        Assert.Equal(SpawnPlace.Shore, clock.PlaceOf(swimmer));
    }

    [Fact]
    public void AnImmunePlayerOrAWorldWithoutNaturalSpawnsGetsNoBoost()
    {
        var clock = new SpawnBoostClock([Shore]);
        var flyer = new StubTarget(Vector3.Zero) { IsFlying = true };
        Assert.Equal(0, Run(clock, [flyer], 30f, _ => SpawnPlace.Shore)[flyer]);

        var player = new StubTarget(Vector3.Zero);
        Assert.Equal(0, Run(clock, [player], 30f, _ => SpawnPlace.Shore, allowed: false)[player]);
    }

    [Fact]
    public void AFullHeadroomStopsTheBoostUntilThereIsRoomAgain()
    {
        var clock = new SpawnBoostClock([Shore]);
        var player = new StubTarget(Vector3.Zero);

        Assert.Equal(0, Run(clock, [player], 30f, _ => SpawnPlace.Shore, living: Shore.Headroom)[player]);
        Assert.True(Run(clock, [player], 30f, _ => SpawnPlace.Shore, living: Shore.Headroom - 1)[player] > 0);
    }

    [Fact]
    public void ARowHoldsInEachOfItsPlacesAndNowhereElse()
    {
        foreach (var rule in SpawnBoostTable.Rules)
        foreach (var place in new[] { SpawnPlace.Shore, SpawnPlace.Ocean, SpawnPlace.SandyShore, SpawnPlace.SpiderDen })
            Assert.Equal((rule.Places & place) != 0, rule.AppliesAt(place));
        Assert.All(SpawnBoostTable.Rules, rule => Assert.False(rule.AppliesAt(SpawnPlace.None)));
    }
}
