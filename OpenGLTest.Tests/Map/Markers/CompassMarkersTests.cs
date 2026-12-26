using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Dungeons;
using VoxelEngine.Map;
using VoxelEngine.Map.Markers;
using VoxelEngine.Simulation.Maps;
using Xunit;

namespace VoxelEngine.Tests.Map.Markers;

/// <summary>
/// What the HUD compass points at (<see cref="CompassMarkers"/>): the nearest of each kind, every other player, nothing the
/// player hid and nothing underfoot.
/// </summary>
public sealed class CompassMarkersTests
{
    private static readonly HashSet<string> NothingHidden = [];
    // Far from the spawn, whose own marker the cases then name
    private static readonly Vector2 Here = new(5000f, -3000f);

    public CompassMarkersTests() => TestContent.EnsureLoaded();

    private static MapPin Pin(MapPinKind kind, float away, string? icon = null, bool own = false) =>
        new(kind, Here + new Vector2(away, 0f), 0f, Icon: icon, Own: own);

    private static string SpawnKind => CompassKinds.KeyOf(new MapPin(MapPinKind.Spawn, default, 0f))!;

    private static CompassMarker[] Pick(IReadOnlySet<string> hidden, params MapPin[] pins) =>
        new CompassMarkers().Pick(pins, Here, hidden).Where(m => m.Kind != SpawnKind).ToArray();

    [Fact]
    public void OnlyTheNearestOfEachKindShows()
    {
        var markers = Pick(NothingHidden,
            Pin(MapPinKind.Waystone, 300f), Pin(MapPinKind.Waystone, -40f), Pin(MapPinKind.Waystone, 90f),
            Pin(MapPinKind.Marked, 700f, "tower"), Pin(MapPinKind.Marked, 500f, "tower"), Pin(MapPinKind.Marked, 900f, "volcano"));

        Assert.Equal([900f, 500f, 40f], markers.Select(m => m.Distance));
        Assert.Equal(3, markers.Select(m => m.Kind).Distinct().Count());
    }

    [Fact]
    public void APlaceMarkedWithAMapAndOneDiscoveredAreOneKindWhenTheyShareAnIcon()
    {
        var marker = Assert.Single(Pick(NothingHidden,
            Pin(MapPinKind.Marked, 300f, "pyramid"), Pin(MapPinKind.Dungeon, 200f, "pyramid")));

        Assert.Equal(200f, marker.Distance);
    }

    [Fact]
    public void EveryOtherPlayerShows()
    {
        var markers = Pick(NothingHidden, Pin(MapPinKind.Player, 10f), Pin(MapPinKind.Player, 20f), Pin(MapPinKind.Player, 30f));

        Assert.Equal(3, markers.Length);
    }

    [Fact]
    public void WildMobsSomebodyElsesAnimalsAndThePlayerThemselfNeverShow()
    {
        var own = Assert.Single(Pick(NothingHidden, Pin(MapPinKind.Hostile, 5f), Pin(MapPinKind.Neutral, 6f),
            Pin(MapPinKind.Tamed, 7f), Pin(MapPinKind.Tamed, 80f, own: true), Pin(MapPinKind.Self, 0f)));

        Assert.True(own.Pin.Own);
    }

    [Fact]
    public void AHiddenKindShowsNoneOfItsPins()
    {
        var waystone = Pin(MapPinKind.Waystone, 40f);
        var hidden = new HashSet<string> { CompassKinds.KeyOf(waystone)! };

        var marker = Assert.Single(Pick(hidden, waystone, Pin(MapPinKind.Waystone, 90f), Pin(MapPinKind.Death, 60f)));
        Assert.Equal(MapPinKind.Death, marker.Pin.Kind);
    }

    [Fact]
    public void TheNearestOfAKindUnderfootShowsNothingInItsPlace()
    {
        Assert.Empty(Pick(NothingHidden, Pin(MapPinKind.Waypoint, 0.3f), Pin(MapPinKind.Waypoint, 50f)));
    }

    [Fact]
    public void TheWorldSpawnShowsUntilHidden()
    {
        var markers = new CompassMarkers();
        Assert.Equal(SpawnKind, Assert.Single(markers.Pick([], Here, NothingHidden)).Kind);
        Assert.Empty(markers.Pick([], Here, new HashSet<string> { SpawnKind }));
    }

    [Fact]
    public void ThePanelListsEveryKindOnceMappedDungeonsIncluded()
    {
        var keys = CompassKinds.All().Select(k => k.Key).ToArray();

        Assert.Equal(keys.Length, keys.Distinct().Count());
        Assert.Contains(CompassKinds.Player, keys);
        foreach (var place in MapPlaces.All)
            Assert.Contains(CompassKinds.KeyOf(new MapPin(MapPinKind.Marked, default, 0f, Icon: MapPlaces.NameOf(place)))!, keys);
        foreach (var dungeon in DungeonRegistry.All.Where(d => d.MapIcon != null))
            Assert.Contains(CompassKinds.KeyOf(new MapPin(MapPinKind.Dungeon, default, 0f, Icon: dungeon.MapIcon))!, keys);
        foreach (var kind in CompassKinds.All())
            Assert.Equal(kind.Key, CompassKinds.KeyOf(kind.Pin));
    }
}
