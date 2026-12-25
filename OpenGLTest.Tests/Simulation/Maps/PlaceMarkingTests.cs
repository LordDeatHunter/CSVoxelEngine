using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Items;
using VoxelEngine.Simulation.Dungeons;
using VoxelEngine.Simulation.Maps;
using VoxelEngine.Simulation.Tower;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Structures;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Maps;

/// <summary>
/// The map items' rules (<see cref="PlaceMarking"/>, <see cref="PlaceMarks"/>, <see cref="MapReadings"/>): each read marks
/// the next nearest place of its kind the player has not marked, a conquered tower is skipped and leaves the map of
/// everyone who marked it (the live <see cref="TowerManager.BossDefeated"/> hook and the join prune) while a volcano's mark
/// stays, a read in a world spends one map only once it found a place (creative none, a refused read none), and the marks
/// survive the save, a save from before volcano maps included.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class PlaceMarkingTests : IDisposable
{
    // A Dynamic seed whose nearest volcano to the origin lies a short way out, so its reads stay quick
    private const int VolcanoSeed = 123456;
    private static readonly TimeSpan ReadWait = TimeSpan.FromSeconds(30);

    private World? _world;

    public PlaceMarkingTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
    }

    public void Dispose()
    {
        _world?.SaveAndDispose();
        WorldSeed.Apply(WorldSeed.Default);
    }

    // A defeated (or standing) record over the tower centered at (x, z), the way the tower manager keeps one
    private static TowerRecord RecordAt(TowerManager towers, StructureLocation tower, bool defeated)
    {
        var record = towers.Track(TowerRecord.Build((tower.X, tower.Z), tower.X, tower.Z, 9,
            [(tower.Y, tower.Y + 8, new[] { (tower.X, tower.Y, tower.Z) }, new[] { (tower.X, tower.Y + 2, tower.Z) })],
            hasSite: false));
        if (defeated) record.AltarState = TowerAltarState.Defeated;
        return record;
    }

    // A flat plateau around the spawn, cheap to stream (a Dynamic world's own terrain is slow to generate cold), small
    // enough to cover no place the reads find; a search passes over whatever it covers all the same
    private static FlatWorldSource Plateau() => new(-40, 40, -40, 40, 64, ContentRegistry.RequireBlock("stone").Id,
        Biome.Forest, warmth: 0.5f, wetness: 0.5f);

    private World NewWorld()
    {
        _world = new World(null!, null!, null!, null!, null!, null!, null, null, worldSource: Plateau());
        _world.Camera.TestTeleport(new Vector3(0.5f, 120f, 0.5f), yaw: -90f, pitch: 0f);
        return _world;
    }

    // Reads the map named <paramref name="map"/> as the local player, and waits for the read to finish
    private static bool Read(World world, string map)
    {
        var used = ContentRegistry.RequireItem(map).OnUse(new ItemUseContext(world.ItemUse, 4f, 0), null).Applied;
        Assert.True(world.Searches.Drain(ReadWait), "a map's read outlived the wait");
        return used;
    }

    [Theory]
    [InlineData(MapPlace.Tower)]
    [InlineData(MapPlace.Volcano)]
    [InlineData(MapPlace.Pyramid)]
    [InlineData(MapPlace.LostGarden)]
    public void EachReadMarksTheNextNearestPlaceOut(MapPlace place)
    {
        if (place == MapPlace.Volcano) WorldSeed.Apply(VolcanoSeed, WorldGenProfile.Dynamic);
        if (place is MapPlace.Pyramid or MapPlace.LostGarden) WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
        var marks = new PlaceMarks();
        Assert.True(PlaceMarking.TryFindNearest(place, 0.5f, 0.5f, (_, _) => false, null, out var nearest));

        // Volcanoes are far apart: two reads already show the second map passing the first's place by
        var previous = -1.0;
        for (var i = 0; i < 2; i++)
        {
            Assert.True(PlaceMarking.TryMarkNearest(place, marks, 0.5f, 0.5f, null, out var found));
            if (i == 0) Assert.Equal((nearest.X, nearest.Z), (found.X, found.Z));
            Assert.True(found.Distance >= previous, "a later map marked a nearer place");
            previous = found.Distance;
        }

        Assert.Equal(2, new HashSet<(int, int)>(marks.Places).Count);
    }

    [Fact]
    public void AVolcanoMarkSitsOnItsAxisTheWayLocateFindsIt()
    {
        WorldSeed.Apply(VolcanoSeed, WorldGenProfile.Dynamic);
        Assert.True(StructureLocator.TryFindVolcano(0, 0, WorldGenerationConfig.VolcanoLocateRings, out var located));
        var marks = new PlaceMarks();

        Assert.True(PlaceMarking.TryMarkNearest(MapPlace.Volcano, marks, 0.5f, 0.5f, null, out _));

        Assert.True(marks.Contains(located.X, located.Z));
    }

    [Theory]
    [InlineData(MapPlace.Pyramid, DungeonDiscovery.PyramidMark)]
    [InlineData(MapPlace.LostGarden, DungeonDiscovery.GardenMark)]
    public void AMapPassesOverAPlaceThePlayerAlreadyDiscovered(MapPlace place, string mark)
    {
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
        Assert.True(PlaceMarking.TryFindNearest(place, 0.5f, 0.5f, (_, _) => false, null, out var nearest));
        var discovered = new DungeonMarks();
        discovered.Add(new DungeonMark(mark, nearest.X, nearest.Z));

        var skip = PlaceMarking.SkipFor(place, new PlaceMarks(), null, discovered);

        Assert.True(skip(nearest.X, nearest.Z));
        if (PlaceMarking.TryFindNearest(place, 0.5f, 0.5f, skip, null, out var found))
            Assert.NotEqual((nearest.X, nearest.Z), (found.X, found.Z));
    }

    [Fact]
    public void AWorldWithoutVolcanoesHasNoneToMark()
    {
        // The default profile raises no volcanoes, wherever the map is read
        Assert.False(PlaceMarking.TryMarkNearest(MapPlace.Volcano, new PlaceMarks(), 0.5f, 0.5f, null, out _));
        Assert.False(PlaceMarking.TryMarkNearest(MapPlace.Volcano, new PlaceMarks(), 90_000.5f, -40_000.5f, null, out _));
    }

    [Fact]
    public void AConqueredTowerIsNeverMarked()
    {
        Assert.True(StructureLocator.TryFindTower(0, 0, WorldGenerationConfig.TowerLocateRings, out var nearest));
        var towers = new TowerManager(null, (_, _) => null);
        RecordAt(towers, nearest, defeated: true);
        var marks = new PlaceMarks();

        Assert.True(PlaceMarking.TryMarkNearest(MapPlace.Tower, marks, 0.5f, 0.5f, towers, out var found));

        Assert.NotEqual((nearest.X, nearest.Z), (found.X, found.Z));
        Assert.False(marks.Contains(nearest.X, nearest.Z));
    }

    [Fact]
    public void ATowerConqueredWhileAwayIsForgottenAndTheRestKept()
    {
        Assert.True(StructureLocator.TryFindTower(0, 0, WorldGenerationConfig.TowerLocateRings, out var nearest));
        var towers = new TowerManager(null, (_, _) => null);
        RecordAt(towers, nearest, defeated: true);
        var marks = new PlaceMarks();
        marks.Add(nearest.X, nearest.Z);
        marks.Add(nearest.X + 5000, nearest.Z);

        Assert.True(PlaceMarking.ForgetConquered(marks, towers));

        Assert.False(marks.Contains(nearest.X, nearest.Z));
        Assert.True(marks.Contains(nearest.X + 5000, nearest.Z));
        Assert.False(PlaceMarking.ForgetConquered(marks, towers));
    }

    [Fact]
    public void ReadingATowerMapInAWorldMarksAndSpendsAndItsFallTakesTheMarkAway()
    {
        Assert.True(StructureLocator.TryFindTower(0, 0, WorldGenerationConfig.TowerLocateRings, out var nearest,
            source: Plateau()));
        var world = NewWorld();
        var map = ContentRegistry.RequireItem("tower_map").Id;
        world.Inventory.Add(map, 2);
        var marks = world.Inventory.TowerMarks;

        Assert.True(Read(world, "tower_map"));

        Assert.True(marks.Contains(nearest.X, nearest.Z));
        Assert.Equal(1, world.Inventory.CountFor(map));
        Assert.Equal(MapPlaces.MarkedText(MapPlace.Tower, nearest.Distance), world.Toast.Text);
        var record = RecordAt(world.Towers, nearest, defeated: false);
        Assert.True(world.Towers.DefeatAt(new Vector3(record.CenterX + 0.5f, nearest.Y, record.CenterZ + 0.5f)));
        Assert.False(marks.Contains(nearest.X, nearest.Z));
    }

    [Fact]
    public void ReadingVolcanoMapsMarksTheNearestThenTheNextAndAConqueredTowerLeavesThemBe()
    {
        WorldSeed.Apply(VolcanoSeed, WorldGenProfile.Dynamic);
        Assert.True(StructureLocator.TryFindVolcano(0, 0, WorldGenerationConfig.VolcanoLocateRings, out var nearest,
            Plateau()));
        var world = NewWorld();
        var map = ContentRegistry.RequireItem("volcano_map").Id;
        world.Inventory.Add(map, 3);
        var marks = world.Inventory.VolcanoMarks;

        Assert.True(Read(world, "volcano_map"));
        Assert.Equal((nearest.X, nearest.Z), Assert.Single(marks.Places));
        Assert.Equal(2, world.Inventory.CountFor(map));

        Assert.True(Read(world, "volcano_map"));
        Assert.Equal(2, marks.Count);
        Assert.NotEqual(marks.Places[0], marks.Places[1]);
        Assert.Equal(1, world.Inventory.CountFor(map));
        Assert.Empty(world.Inventory.TowerMarks.Places);
    }

    [Fact]
    public void ARefusedReadKeepsTheMapAndSaysWhy()
    {
        // The default profile raises no volcanoes: the read finds none, spends nothing and marks nothing
        var world = NewWorld();
        var map = ContentRegistry.RequireItem("volcano_map").Id;
        world.Inventory.Add(map, 1);

        Assert.True(Read(world, "volcano_map"));

        Assert.Equal(1, world.Inventory.CountFor(map));
        Assert.Empty(world.Inventory.VolcanoMarks.Places);
        Assert.Equal(MapPlaces.RefusalText(MapPlace.Volcano), world.Toast.Text);
    }

    [Fact]
    public void CreativeMarksWithoutSpendingAndAReadIsOneAtATime()
    {
        WorldSeed.Apply(VolcanoSeed, WorldGenProfile.Dynamic);
        var world = NewWorld();
        world.Camera.IsCreative = true;
        var map = ContentRegistry.RequireItem("volcano_map").Id;
        world.Inventory.Add(map, 1);
        var use = new ItemUseContext(world.ItemUse, 4f, 0);

        Assert.True(ContentRegistry.RequireItem("volcano_map").OnUse(use, null).Applied);
        // A second read while the first still searches claims nothing
        if (world.ItemUse.Maps.IsReading(world.Inventory))
            Assert.False(ContentRegistry.RequireItem("volcano_map").OnUse(use, null).Applied);
        Assert.True(world.Searches.Drain(ReadWait));

        Assert.Single(world.Inventory.VolcanoMarks.Places);
        Assert.Equal(1, world.Inventory.CountFor(map));
    }

    [Fact]
    public void TheMarksSurviveTheSaveInOrder()
    {
        var a = Inventory.Empty();
        a.TowerMarks.Add(300, -40);
        a.TowerMarks.Add(-2000, 77);
        a.VolcanoMarks.Add(9000, 120);
        a.VolcanoMarks.Add(-12, -14000);
        var b = Inventory.Empty();

        b.Import(a.Export());

        Assert.Equal(a.TowerMarks.Places, b.TowerMarks.Places);
        Assert.Equal(a.VolcanoMarks.Places, b.VolcanoMarks.Places);
        // An equal import changes nothing, so the map's pins never rebuild for it
        var version = b.VolcanoMarks.Version;
        b.Import(a.Export());
        Assert.Equal(version, b.VolcanoMarks.Version);
    }

    [Fact]
    public void ASaveFromBeforeVolcanoMapsLoadsWithNoneAndKeepsItsTowers()
    {
        var a = Inventory.Empty();
        a.TowerMarks.Add(300, -40);
        var data = a.Export();
        data.VolcanoMarks = null;
        var b = Inventory.Empty();
        b.VolcanoMarks.Add(1, 2);

        b.Import(data);

        Assert.Empty(b.VolcanoMarks.Places);
        Assert.Equal(a.TowerMarks.Places, b.TowerMarks.Places);
    }
}
