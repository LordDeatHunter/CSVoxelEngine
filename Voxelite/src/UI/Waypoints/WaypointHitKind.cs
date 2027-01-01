namespace VoxelEngine.UI.Waypoints;

/// <summary>The controls of the waypoint UI.</summary>
public enum WaypointHitKind : byte
{
    /// <summary>Beside the popup or the list.</summary>
    Outside,

    /// <summary>On the popup or the list, but on none of its controls.</summary>
    Panel,

    /// <summary>One of the popup's colors.</summary>
    Color,

    /// <summary>The popup's CREATE or SAVE.</summary>
    Ok,

    /// <summary>The popup's CANCEL.</summary>
    Cancel,

    /// <summary>The list's search field.</summary>
    Search,

    /// <summary>A list row, off its buttons: the map goes there.</summary>
    Row,

    /// <summary>A row's share button.</summary>
    Share,

    /// <summary>A row's pencil.</summary>
    Edit,

    /// <summary>A row's red X.</summary>
    Delete,
}
