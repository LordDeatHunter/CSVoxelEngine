namespace VoxelEngine.Map.Waypoints;

/// <summary>What came of adding a waypoint to a <see cref="WaypointBook"/>.</summary>
public enum WaypointAdd : byte
{
    Added,

    /// <summary>A waypoint already marks that block.</summary>
    Known,

    /// <summary>The book holds <see cref="WaypointConfig.MaxCount"/> already.</summary>
    Full,
}
