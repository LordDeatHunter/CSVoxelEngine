using System;

namespace VoxelEngine.WorldGen.Anomalies;

/// <summary>
/// A slot canyon's cut into the heightmap: a narrow slot of <see cref="HalfWidth"/> each side (its width breathing along
/// it) winding up to <see cref="AnomalyConfig.SlotWander"/> off the straight line from (<see cref="StartX"/>,
/// <see cref="StartZ"/>) along the unit (<see cref="DirX"/>, <see cref="DirZ"/>) for <see cref="Length"/> blocks; its
/// floor runs straight from <see cref="StartFloor"/> to <see cref="EndFloor"/>, the ground at its two ends, so the slot
/// daylights at both and splits the hill between them to the floor. A pure value.
/// </summary>
internal readonly record struct SlotCut(float StartX, float StartZ, float DirX, float DirZ, float Length, float HalfWidth,
    int StartFloor, int EndFloor, float Phase)
{
    /// <summary>The farthest column of the slot from its line.</summary>
    internal float Reach => HalfWidth * 1.3f + AnomalyConfig.SlotWander + 1f;

    /// <summary>The slot's center line at share <paramref name="t"/> of its length.</summary>
    internal (float X, float Z) CenterAt(float t)
    {
        var side = Wander(t);
        return (StartX + DirX * Length * t - DirZ * side, StartZ + DirZ * Length * t + DirX * side);
    }

    /// <summary>The slot's floor at share <paramref name="t"/> of its length.</summary>
    internal int FloorAt(float t) => (int)MathF.Floor(MathUtils.Lerp(StartFloor, EndFloor, t));

    /// <summary>Lowers <paramref name="height"/> to the slot's floor inside it (never raising it); false elsewhere.</summary>
    internal bool Apply(float x, float z, ref int height)
    {
        var dx = x + 0.5f - StartX;
        var dz = z + 0.5f - StartZ;
        var along = dx * DirX + dz * DirZ;
        if (along < 0f || along > Length) return false;
        var t = along / Length;
        var across = dz * DirX - dx * DirZ - Wander(t);
        var half = HalfWidth * (1f + 0.3f * MathF.Sin(t * 23f + Phase));
        if (MathF.Abs(across) > half) return false;
        var floor = FloorAt(t);
        if (floor >= height) return false;
        height = floor;
        return true;
    }

    // The slot's sideways wander at share t: none at its two ends, so it meets the ground where it was measured
    private float Wander(float t) =>
        AnomalyConfig.SlotWander * MathF.Sin(MathF.PI * t) * MathF.Sin(MathF.Tau * 1.3f * t + Phase);
}
