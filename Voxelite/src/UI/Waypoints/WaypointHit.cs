namespace VoxelEngine.UI.Waypoints;

/// <summary>What a click on the waypoint UI landed on (<see cref="WaypointLayout.HitAt"/>).</summary>
/// <param name="Kind">The control.</param>
/// <param name="Index">The list row, or the palette color.</param>
public readonly record struct WaypointHit(WaypointHitKind Kind, int Index = -1);
