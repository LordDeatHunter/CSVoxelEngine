using System;
using System.Collections.Generic;
using System.Globalization;
using VoxelEngine.WorldGen;

namespace VoxelEngine.Simulation.Maps;

/// <summary>What each <see cref="MapPlace"/> is called in content, on the map and in its messages. GL-free.</summary>
public static class MapPlaces
{
    /// <summary>Every kind, in the order their pins are drawn.</summary>
    public static IReadOnlyList<MapPlace> All { get; } = Enum.GetValues<MapPlace>();

    /// <summary>The kind's name in an item's <c>use.place</c>, which is also its map icon
    /// (<c>assets/textures/ui/map/&lt;name&gt;.png</c>).</summary>
    public static string NameOf(MapPlace place) => place switch
    {
        MapPlace.Tower => "tower",
        MapPlace.Volcano => "volcano",
        _ => throw new ArgumentOutOfRangeException(nameof(place), place, null),
    };

    /// <summary>The kind named <paramref name="name"/> (<see cref="NameOf"/>); false for any other name.</summary>
    public static bool TryParse(string? name, out MapPlace place)
    {
        foreach (var candidate in All)
        {
            if (!string.Equals(NameOf(candidate), name, StringComparison.Ordinal)) continue;
            place = candidate;
            return true;
        }
        place = default;
        return false;
    }

    /// <summary>The name its pin shows under the pointer, and its messages say.</summary>
    public static string LabelOf(MapPlace place) => place switch
    {
        MapPlace.Tower => "Battle tower",
        _ => "Volcano",
    };

    /// <summary>How far a map searches for the kind, in blocks from where it is read (its locate rings times its cell).</summary>
    public static int RangeBlocks(MapPlace place) => place switch
    {
        MapPlace.Tower => WorldGenerationConfig.TowerLocateRings * WorldGenerationConfig.TowerCellBlocks,
        _ => WorldGenerationConfig.VolcanoLocateRings * WorldGenerationConfig.VolcanoCellBlocks,
    };

    /// <summary>The toast of a map whose read has started (<see cref="PlaceMarking"/> searches in the background).</summary>
    public const string Reading = "Reading the map...";

    /// <summary>The toast of a map that marked a place <paramref name="distance"/> blocks away.</summary>
    public static string MarkedText(MapPlace place, double distance) =>
        string.Create(CultureInfo.InvariantCulture, $"{LabelOf(place)} marked on your map, {distance:0} blocks away");

    /// <summary>The toast of a map that found nothing to mark: none in range, or, for a volcano in a world that raises
    /// none (only the Dynamic profile has volcanoes), that it never will.</summary>
    public static string RefusalText(MapPlace place)
    {
        if (place == MapPlace.Volcano && WorldSeed.Profile != WorldGenProfile.Dynamic)
            return "This world has no volcanoes to find";
        var label = LabelOf(place).ToLowerInvariant();
        return string.Create(CultureInfo.InvariantCulture,
            $"No unmarked {label} within {RangeBlocks(place)} blocks");
    }
}
