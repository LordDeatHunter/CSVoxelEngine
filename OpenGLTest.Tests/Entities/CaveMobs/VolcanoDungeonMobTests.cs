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
/// they outclass the deep caves' mobs of the same build, and the dungeon (its shaft, halls and arena, and nothing past
/// them) belongs to them alone, as the garrisons of its halls.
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
        var kinds = new[] { false, true }.Select(VolcanoShaftSpawns.KindFor).Distinct().ToArray();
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
    public void TheWholeComplexKeepsOtherSpawnersOutAndOnlyItsHallsRouseAGarrison()
    {
        var previousSeed = WorldSeed.Value;
        var previousProfile = WorldSeed.Profile;
        try
        {
            WorldSeed.Apply(1337, WorldGenProfile.Dynamic);
            var site = VolcanoSites.SiteAt(-8, -4);
            Assert.True(site.Exists && site.Deep.Exists);
            var (ax, az) = (site.Deep.AxisX, site.Deep.AxisZ);
            var layout = VolcanoLayout.Of(site);
            var (fx, fz) = VolcanoLayout.Forward(site);
            const int stair = WorldGenerationConfig.VolcanoShaftStairRadius - 1;
            var arena = (X: ax + fx * 20, Y: WorldGenerationConfig.VolcanoChamberLavaSurfaceY + 3, Z: az + fz * 20);
            var antechamber = VolcanoShaft.WaystoneCells(site)[1];
            var court = VolcanoShaft.WaystoneCells(site)[0];

            // Every part of the dungeon keeps the other spawners out: a hall, the stairs, both waystone rooms, the arena
            var (px, py, pz, _) = VolcanoRooms.Posts(site, 1)[0];
            foreach (var (x, y, z) in new[] { (px, py, pz), (ax - fx * stair, layout.Top - 6, az - fz * stair),
                         (court.X + 1, court.Y, court.Z), (antechamber.X + 1, antechamber.Y, antechamber.Z),
                         (arena.X, arena.Y, arena.Z) })
                Assert.True(VolcanoShaftSpawns.InComplex(x, y, z), $"{x},{y},{z} is outside the complex");
            // Past the rooms' walls, high over the crater and far from any volcano it is no dungeon at all
            Assert.False(VolcanoShaftSpawns.InComplex(ax + VolcanoShaft.Reach + 2, layout.Vault, az));
            Assert.False(VolcanoShaftSpawns.InComplex(ax, site.Floor + 40, az));
            Assert.False(VolcanoShaftSpawns.InComplex(0, 0, 0));

            // A body in a hall, or coming down the last steps toward it, rouses that hall; one high on the first stair,
            // in the antechamber or on the arena rouses none
            for (var floor = 0; floor < VolcanoRooms.Floors; floor++)
            {
                var (x, y, z, _) = VolcanoRooms.Posts(site, floor)[0];
                Assert.True(VolcanoShaftSpawns.TryRousedHall(new Vector3(x + 0.5f, y, z + 0.5f), out var roused, out var which));
                Assert.Equal((site.Deep, floor), (roused.Deep, which));
                Assert.True(VolcanoShaftSpawns.TryRousedHall(new Vector3(x + 0.5f, y + 3, z + 0.5f), out _, out which));
                Assert.Equal(floor, which);
            }
            foreach (var (x, y, z) in new[] { (ax - fx * stair, layout.Top, az - fz * stair),
                         (antechamber.X + 1, antechamber.Y, antechamber.Z), (arena.X, arena.Y, arena.Z) })
                Assert.False(VolcanoShaftSpawns.TryRousedHall(new Vector3(x + 0.5f, y, z + 0.5f), out _, out _), $"{x},{y},{z} rouses a hall");
            // The guards grow no weaker going down
            for (var floor = 1; floor < VolcanoRooms.Floors; floor++)
                Assert.True(VolcanoShaftSpawns.TierOf(floor) >= VolcanoShaftSpawns.TierOf(floor - 1));

            WorldSeed.Apply(1337, WorldGenProfile.Legacy);
            Assert.False(VolcanoShaftSpawns.InComplex(px, py, pz));
            Assert.False(VolcanoShaftSpawns.TryRousedHall(new Vector3(px + 0.5f, py, pz + 0.5f), out _, out _));
        }
        finally
        {
            WorldSeed.Apply(previousSeed, previousProfile);
        }
    }
}
