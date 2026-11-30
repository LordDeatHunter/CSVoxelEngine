using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Simulation;
using Xunit;

namespace VoxelEngine.Tests.Entities;

/// <summary>Only a hostile kind may spawn a champion: a neutral animal or a critter rolls none even when every roll
/// would make one (<see cref="RegionDanger.MayBeChampion"/>).</summary>
public sealed class ChampionAttitudeTests
{
    public ChampionAttitudeTests() => TestContent.EnsureLoaded();

    // Every roll lands at 0: a champion whenever the chance is above nothing
    private sealed class ZeroRandom : Random
    {
        public override float NextSingle() => 0f;
        public override double NextDouble() => 0d;
    }

    [Fact]
    public void OnlyHostileKindsSpawnChampions()
    {
        var manager = new WildlifeManager(WildlifeSpecies.Names.Select(EntityRegistry.Require), null);
        var center = new Vector3(8.5f, 2f, 8.5f);
        var sawHostile = false;
        var sawNeutral = false;
        foreach (var name in WildlifeSpecies.Names)
        {
            if (manager.Spawn(name, center, spawnIn: false) is not { } animal) continue;
            animal.RollChampion(new ZeroRandom());
            var hostile = animal.Type.Attitude == EntityAttitude.Hostile;
            Assert.Equal(hostile, animal.IsChampion);
            sawHostile |= hostile;
            sawNeutral |= !hostile;
        }
        Assert.True(sawHostile && sawNeutral);
    }
}
