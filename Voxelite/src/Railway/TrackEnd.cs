using System.Numerics;

namespace VoxelEngine.Railway;

/// <summary>
/// One end of a planned span: an existing node (<see cref="NodeId"/> not 0) and the side the span hangs off, or a new
/// node at <see cref="Position"/> with <see cref="Yaw"/> and <see cref="Grade"/> whose side is <see cref="Sign"/>.
/// <see cref="Outward"/> is the unit direction the span leaves this end in.
/// </summary>
public readonly record struct TrackEnd(int NodeId, Vector3 Position, float Yaw, float Grade, int Sign)
{
    /// <summary>The unit direction the span leaves this end in.</summary>
    public Vector3 Outward => Vector3.Normalize(TrackHeading.Horizontal(Yaw) + new Vector3(0f, Grade, 0f)) * Sign;
}
