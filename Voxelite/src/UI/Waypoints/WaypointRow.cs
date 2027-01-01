using VoxelEngine.Map.Waypoints;
using VoxelEngine.Simulation.Waystones;

namespace VoxelEngine.UI.Waypoints;

/// <summary>One row of the waypoint list: the waypoint, its realm and how many whole blocks away it is.</summary>
public readonly record struct WaypointRow(Waypoint Waypoint, WaystoneRealm Realm, int Distance);
