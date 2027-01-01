using System;

namespace VoxelEngine.WorldGen.Chambers;

/// <summary>
/// A sinkhole: a round shaft of <see cref="Radius"/> from a chamber's floor at <see cref="TopY"/> down to a lower room
/// whose floor is <see cref="BottomY"/>, its axis drifting by (<see cref="DriftX"/>, <see cref="DriftZ"/>) per block of
/// depth so it is never a drilled tube. <see cref="Distance"/> is an approximate signed distance: negative inside.
/// </summary>
internal readonly record struct ChamberShaft(float X, float Z, float TopY, float BottomY, float Radius, float DriftX, float DriftZ)
{
    /// <summary>The cells the shaft can open.</summary>
    public ChamberBox Bounds
    {
        get
        {
            var drift = (TopY - BottomY) * MathF.Max(MathF.Abs(DriftX), MathF.Abs(DriftZ));
            return ChamberBox.Around(X, BottomY, Z, Radius * 1.3f + drift + 2f, 2f, TopY - BottomY + 3f);
        }
    }

    /// <summary>The signed distance of (x, y, z) to the shaft, and how high it stands over the lower floor.</summary>
    public float Distance(float x, float y, float z, out float above)
    {
        var depth = TopY - y;
        var dx = x - X - DriftX * depth;
        var dz = z - Z - DriftZ * depth;
        // The rim flares a little into the floor above, so the hole has a lip rather than a drilled edge
        var radius = Radius * (1f + 0.3f * MathUtils.SmoothStep(TopY - 3f, TopY + 1f, y));
        above = y - BottomY;
        return MathF.Max(MathF.Sqrt(dx * dx + dz * dz) - radius, MathF.Max(-above, y - TopY - 2f));
    }
}
