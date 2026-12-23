using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.SpawnBoosts;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Simulation.SpawnBoosts;

/// <summary>
/// The wild animals' spawn boosts on a headless shore (<see cref="ShoreTestWorld"/>): a sandy shore reads as one and
/// brings crabs out far more often than the ordinary turns, under the boost's own headroom and never in the wildlife
/// budget's way nor stopped by it, the hard cap still holding; a lake shore brings fresh water's fish and the sea's
/// shore its own; and nothing is boosted away from its place.
/// </summary>
public sealed class ShoreBoostTests
{
    public ShoreBoostTests() => TestContent.EnsureLoaded();

    private const float Dt = 1f / 10f;

    private static readonly SpawnBoostRule Crabs = SpawnBoostTable.Rules.First(r => r.Boosts(Crab.EntityName));
    private static readonly SpawnBoostRule Fishes = SpawnBoostTable.Rules.First(r => r.Boosts(Fish.CodName));

    private static ushort Sand => TerrainGenerator.SandBlock;

    private static WildlifeManager NewManager(MobCaps? caps = null) =>
        new(WildlifeSpecies.Names.Select(EntityRegistry.Require), caps);

    private static StubTarget Player() => new(ShoreTestWorld.PlayerEye);

    // Runs the manager for the seconds round a player standing still
    private static void Run(WildlifeManager manager, ChunkManager chunks, IMobTarget player, float seconds)
    {
        var drops = new DropManager();
        for (var t = 0f; t < seconds; t += Dt)
            manager.Update(Dt, chunks, drops, [player]);
    }

    private static int CountNear(WildlifeManager manager, IMobTarget player, SpawnBoostRule rule) =>
        manager.LivingOfRuleWithin(rule, player.Eye);

    [Fact]
    public void ASandyShoreIsJudgedOneAndALakeShoreAFishingShore()
    {
        var beach = ShoreTestWorld.Build(Sand, Biome.Forest);
        var place = SpawnPlaces.Judge(beach, ShoreTestWorld.PlayerEye, null);
        Assert.True(place.HasFlag(SpawnPlace.Shore) && place.HasFlag(SpawnPlace.SandyShore), $"judged {place}");
        Assert.False(place.HasFlag(SpawnPlace.Ocean));

        var grassy = ShoreTestWorld.Build(ContentRegistry.RequireBlock("grass").Id, Biome.Forest);
        var lake = SpawnPlaces.Judge(grassy, ShoreTestWorld.PlayerEye, null);
        Assert.True(lake.HasFlag(SpawnPlace.Shore), $"judged {lake}");
        Assert.False(lake.HasFlag(SpawnPlace.SandyShore), "grass by a lake is no crab beach");

        var sea = ShoreTestWorld.Build(Sand, Biome.Forest, waterBiome: Biome.Ocean);
        var swimmer = new Vector3(ShoreTestWorld.ShoreX + 20.5f, 1f, 0.5f);
        Assert.True(SpawnPlaces.Judge(sea, swimmer, null).HasFlag(SpawnPlace.Ocean));

        // Far inland nothing is boosted
        var inland = ShoreTestWorld.PlayerEye with { X = -40.5f };
        Assert.Equal(SpawnPlace.None, SpawnPlaces.Judge(beach, inland, null));
    }

    [Fact]
    public void ACrabBeachBringsCrabsOutFarMoreOftenThanTheOrdinaryTurnsUnderItsHeadroom()
    {
        var chunks = ShoreTestWorld.Build(Sand, Biome.Forest);
        var player = Player();

        var ordinary = NewManager();
        ordinary.Places = _ => SpawnPlace.None;
        Run(ordinary, chunks, player, 90f);

        var boosted = NewManager();
        var most = 0;
        var drops = new DropManager();
        for (var t = 0f; t < 90f; t += Dt)
        {
            boosted.Update(Dt, chunks, drops, [player]);
            most = System.Math.Max(most, CountNear(boosted, player, Crabs));
        }

        var plain = CountNear(ordinary, player, Crabs);
        var beach = CountNear(boosted, player, Crabs);
        Assert.True(beach >= plain * 3 && beach >= Crabs.Headroom / 2, $"{beach} crabs on the boosted beach, {plain} without");
        // One turn's group may land on the last free place, never more
        Assert.True(most < Crabs.Headroom + Crabs.GroupMax, $"{most} crabs round the player");
        // A beach is a shore too: only its crabs and the water's fish are boosted
        Assert.All(boosted.Mobs.Where(m => m.IsBoosted), m => Assert.True(Crabs.Boosts(m.Type.Name) || Fishes.Boosts(m.Type.Name)));
        // The small hermit crabs are the critters' own and stay as they were
        Assert.DoesNotContain(boosted.Mobs, m => m.Kind == WildlifeKind.HermitCrab && m.IsBoosted);
    }

    [Fact]
    public void ABoostedCrowdNeitherTakesTheWildlifeBudgetNorIsStoppedByIt()
    {
        var chunks = ShoreTestWorld.Build(Sand, Biome.Forest);
        var player = Player();
        var caps = new MobCaps();
        var manager = NewManager(caps);
        // Deer fill the wildlife budget far off; the ordinary turns have no room left
        var deer = EntityRegistry.Require(Deer.EntityName);
        for (var i = 0; caps.AllowsWildlifeSpawn; i++)
            Assert.NotNull(manager.Spawn(deer.Name, new Vector3(-40.5f + i % 8, 3f, -40.5f + i / 8), spawnIn: false));

        Run(manager, chunks, player, 40f);
        Assert.True(CountNear(manager, player, Crabs) > 0, "a full wildlife budget starved the crab beach");
        Assert.True(manager.LivingBoosted > 0);

        // And the boosted crowd is not counted against it: killing one deer makes room again
        var oneDeer = manager.Mobs.First(m => m.Kind == WildlifeKind.Deer);
        Assert.True(manager.Remove(oneDeer));
        Assert.True(caps.AllowsWildlifeSpawn, "the boosted crabs took the wildlife budget's room");
    }

    [Fact]
    public void TheHardCapStillHoldsForABoost()
    {
        var chunks = ShoreTestWorld.Build(Sand, Biome.Forest);
        var player = Player();
        var caps = new MobCaps();
        var manager = NewManager(caps);
        var deer = EntityRegistry.Require(Deer.EntityName).Name;
        for (var i = 0; caps.ForcedRoom > 0; i++)
            Assert.NotNull(manager.Spawn(deer, new Vector3(-40.5f + i % 16, 3f, -40.5f + i / 16), spawnIn: false));
        var before = manager.LivingCount;

        Run(manager, chunks, player, 30f);
        Assert.Equal(before, manager.LivingCount);
        Assert.Equal(0, caps.ForcedRoom);
    }

    [Fact]
    public void ALakeShoreFillsWithFreshWatersFishAndTheSeasShoreWithItsOwn()
    {
        var player = Player();

        var lake = NewManager();
        Run(lake, ShoreTestWorld.Build(ContentRegistry.RequireBlock("grass").Id, Biome.Forest), player, 60f);
        var lakeFish = lake.Mobs.OfType<Fish>().ToList();
        Assert.True(lakeFish.Count >= Fishes.Headroom / 2, $"{lakeFish.Count} fish at a lake shore");
        Assert.All(lakeFish, f => Assert.Contains(f.Kind, new[] { WildlifeKind.Trout, WildlifeKind.Catfish, WildlifeKind.Salmon }));
        Assert.Contains(lakeFish, f => f.Kind == WildlifeKind.Trout);

        var sea = NewManager();
        Run(sea, ShoreTestWorld.Build(Sand, Biome.Forest, waterBiome: Biome.Ocean), player, 60f);
        var seaFish = sea.Mobs.OfType<Fish>().ToList();
        Assert.NotEmpty(seaFish);
        Assert.DoesNotContain(seaFish, f => f.Kind is WildlifeKind.Trout or WildlifeKind.Catfish);
    }

    [Fact]
    public void NothingIsBoostedAwayFromItsPlace()
    {
        var chunks = ShoreTestWorld.Build(Sand, Biome.Forest);
        var player = Player();
        var manager = NewManager();
        manager.Places = _ => SpawnPlace.SpiderDen;
        Run(manager, chunks, player, 60f);
        Assert.Equal(0, manager.LivingBoosted);
    }
}
