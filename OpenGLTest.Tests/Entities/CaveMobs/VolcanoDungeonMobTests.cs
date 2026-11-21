using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.Simulation.Caves;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Volcanoes;
using Xunit;

namespace VoxelEngine.Tests.Entities.CaveMobs;

/// <summary>
/// The volcano dungeon's mobs: their shipped models keep the contracts of the bases they share with the magmaborn and
/// the shardling, every kind the dungeon spawns can drop the key its chests take (so the dungeon pays its own way),
/// they outclass the deep caves' mobs of the same build, and the dungeon (its shaft and arena, and nothing past them)
/// belongs to them alone.
/// </summary>
[Collection("Worldgen seed")]
public sealed class VolcanoDungeonMobTests
{
    public VolcanoDungeonMobTests() => TestContent.EnsureLoaded();

    private static EntityType Type(string name) => EntityRegistry.Require(name);

    [Fact]
    public void ShippedModelsSatisfyTheirBasesContracts()
    {
        CinderKnight.ValidateContent(Type(CinderKnight.EntityName));
        Ashcaller.ValidateContent(Type(Ashcaller.EntityName));
    }

    [Fact]
    public void EveryKindTheDungeonSpawnsCanDropTheKeyItsChestsTake()
    {
        var key = BlockType.Types.Values.First(b => b.Chest is { IsLocked: true }).Chest!.LockKey;
        var kinds = new[] { 0f, 0.999f }.Select(VolcanoShaftSpawns.KindFor).Distinct().ToArray();
        Assert.Equal(2, kinds.Length);
        Assert.All(kinds, kind => Assert.Contains(Type(kind).LootTable!.AllEntries(),
            e => e.Nested == null && !e.IsEmpty && e.Item == key));
    }

    [Fact]
    public void TheDungeonKindsOutclassTheDeepCavesMobsOfTheirBuild()
    {
        var at = new Vector3(0, 10, 0);
        var knight = new CinderKnight(Type(CinderKnight.EntityName), at, 0, spawnIn: false);
        var magmaborn = new Magmaborn(Type(Magmaborn.EntityName), at, 0, spawnIn: false);
        Assert.True(knight.MaxHealth > magmaborn.MaxHealth);
        Assert.True(knight.MeleeDamage > magmaborn.MeleeDamage);

        var caller = new Ashcaller(Type(Ashcaller.EntityName), at, 0, spawnIn: false);
        var shardling = new Shardling(Type(Shardling.EntityName), at, 0, spawnIn: false);
        Assert.True(caller.MaxHealth > shardling.MaxHealth);
        Assert.True(caller.ShotDamage > shardling.ShotDamage);
        // A bolt must reach the far edge of the caster's band on its low arc
        Assert.True(caller.Tuning.MaxRange < caller.Tuning.ShotSpeed * caller.Tuning.ShotSpeed / ThrownProjectile.Gravity);
    }

    [Fact]
    public void TheDungeonIsTheShaftAndTheArenaAndNothingPastThem()
    {
        var previousSeed = WorldSeed.Value;
        var previousProfile = WorldSeed.Profile;
        try
        {
            WorldSeed.Apply(1337, WorldGenProfile.Dynamic);
            var site = VolcanoSites.SiteAt(-8, -4);
            Assert.True(site.Exists && site.Deep.Exists);
            var (ax, az) = (site.Deep.AxisX, site.Deep.AxisZ);
            var ramp = (WorldGenerationConfig.VolcanoShaftVoidRadius + WorldGenerationConfig.VolcanoShaftRampRadius) / 2;

            Assert.True(VolcanoShaftSpawns.InDungeon(ax + ramp, site.Floor - 30, az));
            Assert.True(VolcanoShaftSpawns.InDungeon(ax, 0, az));
            Assert.True(VolcanoShaftSpawns.InDungeon(ax + 20, WorldGenerationConfig.VolcanoChamberLavaSurfaceY + 1, az));
            // Past the shaft's walls, high over the crater and far from any volcano it is no dungeon
            Assert.False(VolcanoShaftSpawns.InDungeon(ax + VolcanoShaft.Reach + 2, 0, az));
            Assert.False(VolcanoShaftSpawns.InDungeon(ax, site.Floor + 40, az));
            Assert.False(VolcanoShaftSpawns.InDungeon(0, 0, 0));

            WorldSeed.Apply(1337, WorldGenProfile.Legacy);
            Assert.False(VolcanoShaftSpawns.InDungeon(ax, 0, az));
        }
        finally
        {
            WorldSeed.Apply(previousSeed, previousProfile);
        }
    }
}
