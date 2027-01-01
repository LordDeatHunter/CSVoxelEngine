using System.Collections.Generic;
using VoxelEngine.Data;

namespace VoxelEngine.Map.Waypoints;

/// <summary>The colors a waypoint's icon can have. Saves and the wire hold an index, so colors are only ever added at the
/// end.</summary>
public static class WaypointPalette
{
    private static readonly Rgba[] Swatches =
    [
        new(255, 176, 64),
        new(238, 92, 80),
        new(244, 134, 190),
        new(178, 124, 244),
        new(92, 156, 250),
        new(82, 214, 220),
        new(112, 210, 98),
        new(240, 240, 232),
    ];

    public static IReadOnlyList<Rgba> Colors => Swatches;

    public static int Count => Swatches.Length;

    /// <summary>The color of <paramref name="index"/>; an index past the end is the first one.</summary>
    public static Rgba Of(byte index) => Swatches[index < Swatches.Length ? index : 0];
}
