using System;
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
[Trait("Isolation", "Seed")]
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
    public void MobsSpawnOnlyInTheMiniDungeonsWhileTheWholeComplexKeepsOtherSpawnersOut()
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
            var top = VolcanoShaft.ThroatTop(site);
            var arenaY = WorldGenerationConfig.VolcanoChamberLavaSurfaceY + 1;

            // A dungeon chest's own room is a spawning floor; the spiral, the void, the waystone room and the arena are
            // not, though all of them keep the other spawners out
            var (cx, cy, cz, _) = VolcanoDungeons.Chests(site)[0];
            var room = (x: cx + Math.Sign(ax - cx), z: cz + Math.Sign(az - cz));
            Assert.True(VolcanoShaftSpawns.InDungeon(room.x, cy, room.z));
            var (wx, wy, wz) = VolcanoShaft.WaystoneCell(site);
            foreach (var (x, y, z) in new[] { (ax + ramp, top - 30, az), (ax, 0, az), (ax + 20, arenaY, az),
                         (wx + Math.Sign(ax - wx), wy, wz + Math.Sign(az - wz)) })
            {
                Assert.False(VolcanoShaftSpawns.InDungeon(x, y, z), $"{x},{y},{z} spawns");
                Assert.True(VolcanoShaftSpawns.InComplex(x, y, z), $"{x},{y},{z} is outside the complex");
            }
            Assert.True(VolcanoShaftSpawns.InComplex(room.x, cy, room.z));
            // Past the dungeons' walls, high over the crater and far from any volcano it is no dungeon at all
            Assert.False(VolcanoShaftSpawns.InComplex(ax + VolcanoShaft.Reach + 2, 0, az));
            Assert.False(VolcanoShaftSpawns.InComplex(ax, site.Floor + 40, az));
            Assert.False(VolcanoShaftSpawns.InComplex(0, 0, 0));

            WorldSeed.Apply(1337, WorldGenProfile.Legacy);
            Assert.False(VolcanoShaftSpawns.InComplex(ax, 0, az));
            Assert.False(VolcanoShaftSpawns.InDungeon(room.x, cy, room.z));
        }
        finally
        {
            WorldSeed.Apply(previousSeed, previousProfile);
        }
    }
}
