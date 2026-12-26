using System.Numerics;

namespace VoxelEngine.Map.Waypoints;

/// <summary>One waypoint of the local player (<see cref="WaypointBook"/>).</summary>
/// <param name="Id">What the lists and buttons know it by; given out for the session, never saved.</param>
/// <param name="Name">Its name, cleaned like a waystone's.</param>
/// <param name="Color">Its icon's color, an index into <see cref="WaypointPalette"/>.</param>
/// <param name="X">The block it marks.</param>
/// <param name="Y">The block's height.</param>
/// <param name="Z">The block it marks.</param>
/// <param name="IsDeath">Whether it is the one the player's last death left: it can only be deleted.</param>
public readonly record struct Waypoint(int Id, string Name, byte Color, int X, int Y, int Z, bool IsDeath = false)
{
    /// <summary>The middle of its block, world XZ.</summary>
    public Vector2 Middle => new(X + 0.5f, Z + 0.5f);

    /// <summary>What the chat carries of it.</summary>
    public WaypointShare Share => new(Name, Color, X, Y, Z);
}
