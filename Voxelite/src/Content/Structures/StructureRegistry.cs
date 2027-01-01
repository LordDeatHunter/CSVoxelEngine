using System;
using VoxelEngine.WorldGen;
using System.Collections.Generic;
using System.Linq;

namespace VoxelEngine.Content.Structures;

/// <summary>Every structure template by kind and role (ruin or waystone satellite), published once by
/// <c>ContentRegistry.Load</c>, then read-only.</summary>
public static class StructureRegistry
{
    /// <summary>The largest footprint edge a template may have: the placements' chunk reach assumes it.</summary>
    public const int MaxSize = 17;

    /// <summary>The largest footprint edge a room template may have: rooms are placed by <c>RoomLayoutBuilder</c>
    /// inside their structure's own extent, never through the placements' chunk reach.</summary>
    public const int MaxRoomSize = 33;

    /// <summary>The largest footprint edge a sky home may have: <c>SkyHomes</c> knows its sites' own reach.</summary>
    public const int MaxHomeSize = 25;

    /// <summary>The tallest a template may be.</summary>
    public const int MaxHeight = 24;

    private static StructureTemplate[] _all = [];
    private static StructureTemplate[][] _ruins = EmptyByKind();
    private static StructureTemplate[][] _satellites = EmptyByKind();
    private static Dictionary<string, StructureTemplate[]> _rooms = [];

    /// <summary>Every template, ruins and satellites, in file-name order.</summary>
    public static IReadOnlyList<StructureTemplate> All => _all;

    /// <summary>The ruin templates of one kind (never a satellite), in file-name order.</summary>
    public static IReadOnlyList<StructureTemplate> Of(StructureKind kind) => _ruins[(int)kind];

    /// <summary>The waystone satellite templates of one kind, in file-name order.</summary>
    public static IReadOnlyList<StructureTemplate> SatellitesOf(StructureKind kind) => _satellites[(int)kind];

    /// <summary>The room templates of one set (<see cref="RoomSpec.Set"/>), in file-name order; empty for an unknown set.</summary>
    public static IReadOnlyList<StructureTemplate> RoomsOf(string set) =>
        _rooms.TryGetValue(set, out var rooms) ? rooms : [];

    /// <summary>Picks a template of the kind and role (and, for surface, the biome) from a unit roll by weight: a ruin, or
    /// with <paramref name="satellite"/> a waystone satellite. False when none qualifies.</summary>
    public static bool TryPick(StructureKind kind, Biome? biome, float roll, out StructureTemplate template, bool satellite = false)
    {
        template = null!;
        var pool = (satellite ? _satellites : _ruins)[(int)kind];
        var total = 0f;
        foreach (var t in pool)
            if (Allows(t, biome)) total += t.Weight;
        if (total <= 0f) return false;

        var target = roll * total;
        foreach (var t in pool)
        {
            if (!Allows(t, biome)) continue;
            template = t;
            target -= t.Weight;
            if (target < 0f) return true;
        }
        return true;
    }

    private static bool Allows(StructureTemplate t, Biome? biome) =>
        t.Biomes == null || biome == null || Array.IndexOf(t.Biomes, biome.Value) >= 0;

    internal static void Publish(IEnumerable<StructureTemplate> templates)
    {
        _all = templates.ToArray();
        _ruins = ByKind(satellite: false);
        _satellites = ByKind(satellite: true);
        _rooms = _all.Where(t => t.Room != null).GroupBy(t => t.Room!.Set).ToDictionary(g => g.Key, g => g.ToArray());
    }

    private static StructureTemplate[][] EmptyByKind() =>
        Enum.GetValues<StructureKind>().Select(_ => Array.Empty<StructureTemplate>()).ToArray();

    private static StructureTemplate[][] ByKind(bool satellite) =>
        Enum.GetValues<StructureKind>().Select(k => _all.Where(t => t.Kind == k && t.Satellite == satellite).ToArray()).ToArray();
}
