using System;
using System.Collections.Generic;
using System.Globalization;
using VoxelEngine.Simulation.Dungeons;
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
        MapPlace.Pyramid => DungeonDiscovery.PyramidIcon,
        MapPlace.LostGarden => DungeonDiscovery.GardenMark,
        MapPlace.Den => "den",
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
        MapPlace.Pyramid => DungeonDiscovery.PyramidLabel,
        MapPlace.LostGarden => DungeonDiscovery.GardenLabel,
        MapPlace.Den => "Spider den",
        _ => "Volcano",
    };

    private static string PluralOf(MapPlace place) => place switch
    {
        MapPlace.Tower => "battle towers",
        MapPlace.Pyramid => "desert pyramids",
        MapPlace.LostGarden => "Lost Gardens",
        MapPlace.Den => "spider dens",
        _ => "volcanoes",
    };

    /// <summary>How far a map searches for the kind, in blocks from where it is read (its locate rings times its cell).</summary>
    public static int RangeBlocks(MapPlace place) => place switch
    {
        MapPlace.Tower => WorldGenerationConfig.TowerLocateRings * WorldGenerationConfig.TowerCellBlocks,
        MapPlace.Pyramid => PyramidConfig.LocateRings * PyramidConfig.CellBlocks,
        MapPlace.LostGarden => GardenConfig.LocateRings * SkyIslandConfig.LandmassCellBlocks,
        MapPlace.Den => SpiderDenConfig.LocateRings << SpiderDenConfig.CellShift,
        _ => WorldGenerationConfig.VolcanoLocateRings * WorldGenerationConfig.VolcanoCellBlocks,
    };

    /// <summary>The toast of a map whose read has started (<see cref="PlaceMarking"/> searches in the background).</summary>
    public const string Reading = "Reading the map...";

    /// <summary>The toast of a map that marked a place <paramref name="distance"/> blocks away.</summary>
    public static string MarkedText(MapPlace place, double distance) =>
        string.Create(CultureInfo.InvariantCulture, $"{LabelOf(place)} marked on your map, {distance:0} blocks away");

    /// <summary>Whether a world of the current profile raises the kind at all: volcanoes, pyramids and Lost Gardens stand
    /// in Dynamic worlds only.</summary>
    public static bool ExistsInWorld(MapPlace place) =>
        place is MapPlace.Tower or MapPlace.Den || WorldSeed.Profile == WorldGenProfile.Dynamic;

    /// <summary>The toast of a map that found nothing to mark: none in range, or, for a kind the world never raises
    /// (<see cref="ExistsInWorld"/>), that it never will.</summary>
    public static string RefusalText(MapPlace place)
    {
        if (!ExistsInWorld(place)) return $"This world has no {PluralOf(place)} to find";
        return string.Create(CultureInfo.InvariantCulture,
            $"No unmarked {LabelOf(place).ToLowerInvariant()} within {RangeBlocks(place)} blocks");
    }
}
