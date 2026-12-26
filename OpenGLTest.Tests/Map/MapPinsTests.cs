using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Dungeons;
using VoxelEngine.Entities;
using VoxelEngine.Entities.GardenMobs;
using VoxelEngine.Entities.Taming;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Map;
using VoxelEngine.Map.Waypoints;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Simulation.Dungeons;
using VoxelEngine.Simulation.Maps;
using VoxelEngine.Simulation.Waystones;
using VoxelEngine.UI.Hud;
using Xunit;

namespace VoxelEngine.Tests.Map;

public sealed class MapPinsTests
{
    private static EntityType Kind(EntityAttitude attitude) => new()
    {
        Name = "test", DisplayName = "Test", MaxHealth = 1, ModelPath = "", Model = null!, Attitude = attitude,
    };

    [Fact]
    public void AMobsPinColorComesFromItsKindsAttitude()
    {
        Assert.Equal(MapPinKind.Hostile, MapPins.KindOf(Kind(EntityAttitude.Hostile)));
        Assert.Equal(MapPinKind.Neutral, MapPins.KindOf(Kind(EntityAttitude.Neutral)));
    }

    // No marks of any kind of place
    private static PlaceMarks NoMarks(MapPlace place) => new();

    [Fact]
    public void AMarkedPlaceIsAPinWithItsKindsIconAndLabelUntilItsMarkGoes()
    {
        var pins = new MapPins();
        var marks = MapPlaces.All.ToDictionary(p => p, _ => new PlaceMarks());
        var waystones = new DiscoveredWaystones();
        void Collect() => pins.Collect(MapLayer.Surface, Vector3.Zero, 0f, Array.Empty<RemotePlayer>(), Array.Empty<Mob>(),
            waystones, p => marks[p], new DungeonMarks());

        Collect();
        Assert.DoesNotContain(pins.Pins, p => p.Kind == MapPinKind.Marked);

        marks[MapPlace.Tower].Add(640, -1280);
        marks[MapPlace.Volcano].Add(-900, 4100);
        Collect();
        var tower = Assert.Single(pins.Pins, p => p.Kind == MapPinKind.Marked && p.Icon == MapPlaces.NameOf(MapPlace.Tower));
        var volcano = Assert.Single(pins.Pins, p => p.Kind == MapPinKind.Marked && p.Icon == MapPlaces.NameOf(MapPlace.Volcano));
        Assert.Equal(new Vector2(640.5f, -1279.5f), tower.Position);
        Assert.Equal(new Vector2(-899.5f, 4100.5f), volcano.Position);
        Assert.Equal(MapPlaces.LabelOf(MapPlace.Volcano), volcano.Label);
        Assert.NotEqual(tower.Label, volcano.Label);
        Assert.True(volcano.IsIcon && volcano.HoldsToRim);

        marks[MapPlace.Tower].Remove(640, -1280);
        Collect();
        Assert.Equal(volcano, Assert.Single(pins.Pins, p => p.Kind == MapPinKind.Marked));
        // The local player's own arrow is always there, drawn last
        Assert.Equal(MapPinKind.Self, pins.Pins[^1].Kind);
    }

    [Fact]
    public void EveryKindOfPlaceHasAMapIcon()
    {
        foreach (var place in MapPlaces.All)
            Assert.True(System.IO.File.Exists(System.IO.Path.Combine(TestContent.FindAssetsRoot(), "textures", "ui", "map",
                MapPlaces.NameOf(place) + ".png")), $"{place} has no map icon");
    }

    [Fact]
    public void ADiscoveredDungeonIsAPinWithItsKindsIconAndLabelWhileItsKindIsMapped()
    {
        var pins = new MapPins();
        var dungeons = new DungeonMarks();
        void Collect() => pins.Collect(MapLayer.Surface, Vector3.Zero, 0f, Array.Empty<RemotePlayer>(), Array.Empty<Mob>(),
            new DiscoveredWaystones(), NoMarks, dungeons);

        var mapped = DungeonRegistry.All.First(s => s.MapIcon != null);
        dungeons.Add(new DungeonMark(mapped.Name, 96, -32));
        // A kind that is no longer loaded has no icon to draw
        dungeons.Add(new DungeonMark("no_such_dungeon", 0, 0));
        Collect();
        var pin = Assert.Single(pins.Pins, p => p.Kind == MapPinKind.Dungeon);
        Assert.Equal(new Vector2(96.5f, -31.5f), pin.Position);
        Assert.Equal(mapped.MapIcon, pin.Icon);
        Assert.Equal(mapped.MapLabel, pin.Label);
        Assert.True(pin.IsIcon);
    }

    [Fact]
    public void WaypointsArePinsInTheirColorAndTheDeathOneHasItsOwnKind()
    {
        var pins = new MapPins();
        var book = new WaypointBook();
        void Collect() => pins.Collect(MapLayer.Surface, Vector3.Zero, 0f, Array.Empty<RemotePlayer>(), Array.Empty<Mob>(),
            new DiscoveredWaystones(), NoMarks, new DungeonMarks(), waypoints: book);

        book.Create(new WaypointShare("Home", 3, -10, 64, 20));
        book.MarkDeath(500, 12, -500, "day 1 12:00");
        Collect();
        var home = Assert.Single(pins.Pins, p => p.Kind == MapPinKind.Waypoint);
        Assert.Equal(("Home", (byte)3, new Vector2(-9.5f, 20.5f)), (home.Label, home.Color, home.Position));
        var death = Assert.Single(pins.Pins, p => p.Kind == MapPinKind.Death);
        Assert.True(home is { IsIcon: true, HoldsToRim: true } && death is { IsIcon: true, HoldsToRim: true });
        Assert.NotEqual(home.Sprite, death.Sprite);

        // An edit and a delete show at once
        book.Edit(book.Items[0].Id, "Base", 5);
        book.Delete(book.Death!.Value.Id);
        Collect();
        Assert.Equal("Base", Assert.Single(pins.Pins, p => p.Kind == MapPinKind.Waypoint).Label);
        Assert.DoesNotContain(pins.Pins, p => p.Kind == MapPinKind.Death);
    }

    [Fact]
    public void AStatueNobodyWokeHasNoPinUntilItWakes()
    {
        TestContent.EnsureLoaded();
        var statue = new WokenStatue(EntityRegistry.Require(WokenStatue.EntityName), new Vector3(4f, 10f, -8f),
            spawnIn: false);
        statue.Hide();
        var pins = new MapPins();
        int MobPins()
        {
            pins.Collect(MapLayer.Surface, Vector3.Zero, 0f, Array.Empty<RemotePlayer>(), new Mob[] { statue },
                new DiscoveredWaystones(), NoMarks, new DungeonMarks());
            return pins.Pins.Count(p => p.Kind != MapPinKind.Self);
        }

        Assert.Equal(0, MobPins());
        statue.Wake();
        Assert.Equal(1, MobPins());
    }

    [Fact]
    public void ATamedAnimalIsANamedIconAndOnlyItsOwnersMinimapHoldsItToTheRim()
    {
        TestContent.EnsureLoaded();
        var camel = Assert.IsAssignableFrom<Animal>(WildlifeSpecies.Create(EntityRegistry.Require("camel"),
            new Vector3(40f, 10f, -8f), spawnIn: false));
        var pins = new MapPins();
        MapPin[] MobPins(string key)
        {
            pins.Collect(MapLayer.Surface, Vector3.Zero, 0f, Array.Empty<RemotePlayer>(), new Mob[] { camel },
                new DiscoveredWaystones(), NoMarks, new DungeonMarks(), key);
            return pins.Pins.Where(p => p.Kind != MapPinKind.Self).ToArray();
        }

        var wild = Assert.Single(MobPins(TameBond.MirrorKey(1)));
        Assert.False(wild.IsIcon);
        Assert.False(wild.HoldsToRim);

        camel.MirrorBond(new NetBond(TameBond.TamedBit, 1, 0, null, 1f));
        var own = Assert.Single(MobPins(TameBond.MirrorKey(1)));
        Assert.Equal(MapPinKind.Tamed, own.Kind);
        Assert.True(own.IsIcon);
        Assert.Equal(camel.LabelName, own.Label);
        Assert.True(own.HoldsToRim);
        // Somebody else's pet shows as tamed too, but is not worth the rim
        var other = Assert.Single(MobPins(TameBond.MirrorKey(2)));
        Assert.Equal(MapPinKind.Tamed, other.Kind);
        Assert.False(other.HoldsToRim);

        // Ridden, its rider's arrow stands for it
        camel.MirrorBond(new NetBond(TameBond.TamedBit | TameBond.SaddledBit | TameBond.RiddenBit, 1, 1, [1], 1f));
        Assert.Empty(MobPins(TameBond.MirrorKey(1)));
    }

    [Fact]
    public void ACaveSliceShowsOnlyTheMobsInItsHeightBand()
    {
        var slice = MapLayer.CaveAt(-40f);
        Assert.True(MapPins.ShowsMobAt(slice, -40f));
        Assert.False(MapPins.ShowsMobAt(slice, 70f));
        Assert.False(MapPins.ShowsMobAt(slice, slice.BottomY - 10f));
        // Over the surface every mob shows, however high or low
        Assert.True(MapPins.ShowsMobAt(MapLayer.Surface, 70f));
        Assert.True(MapPins.ShowsMobAt(MapLayer.Surface, -40f));
    }

    [Fact]
    public void AMobsArrowPointsWhereItsBodyFaces()
    {
        // A mob turns to face a point with Facing = atan2(-dx, -dz) (the model faces -Z at 0), as Slime does
        foreach (var (dx, dz) in new[] { (0f, -1f), (1f, 0f), (0f, 1f), (-1f, 0f), (1f, -1f), (-3f, 2f) })
        {
            var facing = MathF.Atan2(-dx, -dz);
            var expected = Compass.BearingTo(0f, 0f, dx, dz);
            Assert.True(MathF.Abs(Compass.WrapDelta(MapPins.HeadingOfFacing(facing) - expected)) < 0.01f,
                $"toward ({dx}, {dz})");
            var heading = MapPins.HeadingOfFacing(facing);
            Assert.InRange(heading, 0f, 360f);
        }
    }
}
