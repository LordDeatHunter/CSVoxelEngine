namespace VoxelEngine.Config;

/// <summary>Waypoint tuning: how many a player keeps, the bounds a shared one is held to, and the double click on the map
/// that makes one.</summary>
public static class WaypointConfig
{
    // Waypoints one world keeps, the death waypoint aside
    public const int MaxCount = 200;
    // The farthest block a waypoint may name along X or Z, and the highest or deepest
    public const int MaxCoordinate = 30_000_000;
    public const int MaxHeight = 10_000;

    // Two clicks on the map this close in time (seconds) and place (canvas units) are a double click
    public const float DoubleClickSeconds = 0.35f;
    public const float DoubleClickDistance = 10f;
}
