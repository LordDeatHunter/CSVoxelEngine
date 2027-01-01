using System.Globalization;
using VoxelEngine.Map.Waypoints;

namespace VoxelEngine.UI.Waypoints;

/// <summary>The waypoint UI's words.</summary>
public static class WaypointText
{
    public const string ListTitle = "WAYPOINTS";
    public const string SearchPlaceholder = "Search waypoints...";
    public const string None = "No waypoints yet. Double-click the map to make one";
    public const string ListHint = "Click a waypoint to see it on the map";
    public const string ShareTip = "Share in chat";
    public const string RenameTip = "Rename";
    public const string DeleteTip = "Delete";
    public const string DeleteAgainTip = "Click again to delete";
    public const string CardHint = "Click to add";
    public static readonly string Full = $"You have {WaypointConfig.MaxCount} waypoints, the most a world keeps";

    public static string Distance(int blocks) => string.Create(CultureInfo.InvariantCulture, $"{blocks} blocks");

    /// <summary>The system line answering a click on a shared waypoint.</summary>
    public static string TakenLine(string name, WaypointAdd outcome) => outcome switch
    {
        WaypointAdd.Added => $"{name} added to your waypoints",
        WaypointAdd.Known => "You already have a waypoint there",
        _ => Full,
    };
}
