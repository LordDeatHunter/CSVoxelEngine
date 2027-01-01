using System.Collections.Generic;
using VoxelEngine.Content.Dungeons;
using VoxelEngine.Simulation.Maps;

namespace VoxelEngine.Map.Markers;

/// <summary>
/// The kinds the HUD compass sorts the map's pins into. Things that share an icon are one kind, so a pyramid marked with a
/// map and one the player came near are both "pyramid". GL-free.
/// </summary>
public static class CompassKinds
{
    /// <summary>The kind of the other players, the only one that shows every one of its pins.</summary>
    public const string Player = "player";

    /// <summary>The kind of <paramref name="pin"/>, or null for one the compass never shows: the player themself, a wild mob
    /// and somebody else's tamed animal.</summary>
    public static string? KeyOf(in MapPin pin) => pin.Kind switch
    {
        MapPinKind.Player => Player,
        MapPinKind.Self or MapPinKind.Hostile or MapPinKind.Neutral => null,
        MapPinKind.Tamed when !pin.Own => null,
        _ => pin.Sprite,
    };

    /// <summary>Every kind, in the compass panel's order. Built from the content that is loaded, so a new dungeon with a map
    /// icon gets its row by itself.</summary>
    public static IReadOnlyList<CompassKind> All()
    {
        var kinds = new List<CompassKind>();
        void Add(MapPinKind kind, string label, string? icon = null)
        {
            var pin = new MapPin(kind, default, 0f, label, icon, Own: true);
            var key = KeyOf(pin)!;
            if (!kinds.Exists(k => k.Key == key)) kinds.Add(new CompassKind(key, label, pin));
        }

        Add(MapPinKind.Spawn, "World spawn");
        Add(MapPinKind.Waystone, "Waystone");
        foreach (var place in MapPlaces.All)
            Add(MapPinKind.Marked, MapPlaces.LabelOf(place), MapPlaces.NameOf(place));
        foreach (var dungeon in DungeonRegistry.All)
            if (dungeon is { MapIcon: { } icon, MapLabel: { } label })
                Add(MapPinKind.Dungeon, label, icon);
        Add(MapPinKind.Waypoint, "Waypoint");
        Add(MapPinKind.Death, "Last death");
        Add(MapPinKind.Tamed, "Your tamed animal");
        Add(MapPinKind.Player, "Other players");
        return kinds;
    }
}
