using System.Numerics;
using VoxelEngine.Railway;

namespace VoxelEngine.WorldGen.RailTunnels;

/// <summary>
/// One sample of a line's track (<see cref="RailLink.Samples"/>): the bed point, the horizontal unit normal (across the
/// track, to its left), how far along the line it lies and which span holds it.
/// </summary>
public readonly record struct RailSample(Vector3 Point, Vector2 Normal, float Distance, int Span)
{
    /// <summary>The cell under the bed, which holds the track up (the tunnel's air starts over it): the one under the
    /// cell the rails' body lies in (<see cref="TrackGraph.BodyLift"/> over the bed), so the rails' cell and the rider's
    /// over it are the first two air rows.</summary>
    public int Ground => (int)System.MathF.Floor(Point.Y + TrackGraph.BodyLift) - 1;

    /// <summary>The world column <paramref name="across"/> blocks across the track from the bed point.</summary>
    public (int X, int Z) Column(float across) =>
        ((int)System.MathF.Floor(Point.X + Normal.X * across), (int)System.MathF.Floor(Point.Z + Normal.Y * across));
}
