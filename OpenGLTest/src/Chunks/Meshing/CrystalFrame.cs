using System.Numerics;

namespace VoxelEngine.Chunks.Meshing;

/// <summary>
/// One side of a cell as the space its crystals grow in (<see cref="CrystalSpike"/>): X along the edge from the face's
/// corner 0 to its corner 1, Y from corner 0 to corner 3, Z out of the face. Right-handed on all six sides, so the
/// windings carry over.
/// </summary>
internal readonly struct CrystalFrame
{
    private readonly Vector3 _center, _x, _y, _z;

    public CrystalFrame(int face)
    {
        var (normal, corners) = Chunk.CubeFaces[face];
        _center = (corners[0] + corners[2]) * 0.5f;
        _x = corners[1] - corners[0];
        _y = corners[3] - corners[0];
        _z = normal;
    }

    /// <summary>A direction of the frame as a direction in the cell.</summary>
    public Vector3 Direction(Vector3 local) => _x * local.X + _y * local.Y + _z * local.Z;

    /// <summary>A point of the frame, measured from the face's center, as a point in the cell.</summary>
    public Vector3 Position(Vector3 local) => _center + Direction(local);
}
