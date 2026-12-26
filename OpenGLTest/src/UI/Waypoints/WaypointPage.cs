namespace VoxelEngine.UI.Waypoints;

/// <summary>What of the waypoint UI is up over the map screen (<see cref="WaypointView"/>).</summary>
public enum WaypointPage : byte
{
    Closed,

    /// <summary>The popup that makes a waypoint or edits one.</summary>
    Edit,

    /// <summary>The list of them.</summary>
    List,
}
