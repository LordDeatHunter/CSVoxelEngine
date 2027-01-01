using System;
using System.Numerics;
using VoxelEngine.Items;
using VoxelEngine.Simulation.Maps;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Maps;

/// <summary>The map items' rules (<see cref="PlaceMarking"/>, <see cref="PlaceMarks"/>, <see
/// cref="MapReadings"/>).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class PlaceMarkingTests : IDisposable
{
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
        Assert.Equal(MapPlaces.RefusalText(MapPlace.Volcano), world.Hud.Toast.Text);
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
