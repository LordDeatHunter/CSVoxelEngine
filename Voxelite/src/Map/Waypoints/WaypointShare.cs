using VoxelEngine.Simulation.Waystones;

namespace VoxelEngine.Map.Waypoints;

/// <summary>A waypoint as a chat line carries it: its name, color and block, nothing of whose it was. One that came from
/// anywhere else (the wire, a file, a text field) goes through <see cref="TryClean"/> first.</summary>
public readonly record struct WaypointShare(string Name, byte Color, int X, int Y, int Z)
{
    /// <summary>The coordinates as the UI shows them.</summary>
    public string Coordinates => $"{X}, {Y}, {Z}";

    /// <summary>The chat line that carries it, whole in words for a log that draws no card.</summary>
    public string ChatText => $"shared a waypoint: {Name} ({Coordinates})";

    /// <summary>
    /// The waypoint these raw fields name, or false when they name none: a name with nothing printable left
    /// (<see cref="WaystoneNames.TrySanitize"/>, which also cuts it to length), a color the palette does not have, or a
    /// block past <see cref="WaypointConfig.MaxCoordinate"/> or <see cref="WaypointConfig.MaxHeight"/>.
    /// </summary>
    public static bool TryClean(string? name, int color, int x, int y, int z, out WaypointShare share)
    {
        share = default;
        if (!WaystoneNames.TrySanitize(name, out var clean)) return false;
        if (color < 0 || color >= WaypointPalette.Count) return false;
        if (!InBounds(x, WaypointConfig.MaxCoordinate) || !InBounds(y, WaypointConfig.MaxHeight)
            || !InBounds(z, WaypointConfig.MaxCoordinate)) return false;
        share = new WaypointShare(clean, (byte)color, x, y, z);
        return true;
    }

    // Not Math.Abs, which throws on int.MinValue
    private static bool InBounds(int value, int bound) => value >= -bound && value <= bound;
}
