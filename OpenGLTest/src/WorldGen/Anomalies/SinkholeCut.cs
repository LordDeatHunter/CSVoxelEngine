using System;

namespace VoxelEngine.WorldGen.Anomalies;

/// <summary>
/// A sinkhole's cut into the heightmap: a shaft of <see cref="Radius"/> (its wall wobbling by
/// <see cref="AnomalyConfig.SinkholeWallWobble"/> round three lobes turned by <see cref="Phase"/>) from the
/// <see cref="Ground"/> at its center down to a flat <see cref="Floor"/>. Over half the circle from
/// <see cref="LedgeAngle"/> a shelf <see cref="AnomalyConfig.SinkholeLedgeWidth"/> wide runs down the wall from just under
/// the mouth to <see cref="AnomalyConfig.SinkholeLedgeShare"/> of the depth, and round the mouth the ground slumps out to
/// <see cref="AnomalyConfig.SinkholeSlumpRadii"/> radii. A pure value.
/// </summary>
internal readonly record struct SinkholeCut(float CenterX, float CenterZ, float Radius, int Ground, int Floor, float Phase,
    float LedgeAngle)
{
    /// <summary>The farthest column the slump reaches from the center.</summary>
    internal float Reach => Radius * (1f + AnomalyConfig.SinkholeWallWobble) * AnomalyConfig.SinkholeSlumpRadii + 1f;

    /// <summary>
    /// Lowers <paramref name="height"/> to the shaft's floor or ledge inside it (never raising it) and slumps it round the
    /// mouth. Returns 2 inside the shaft, 1 on the slump and 0 (unchanged) elsewhere.
    /// </summary>
    internal int Apply(float x, float z, ref int height)
    {
        var dx = x + 0.5f - CenterX;
        var dz = z + 0.5f - CenterZ;
        var d2 = dx * dx + dz * dz;
        if (d2 >= Reach * Reach) return 0;
        var angle = MathF.Atan2(dz, dx);
        var wall = Radius * (1f + AnomalyConfig.SinkholeWallWobble * MathF.Sin(3f * angle + Phase));
        var d = MathF.Sqrt(d2);
        var r = d / wall;
        if (r >= 1f)
        {
            var slump = AnomalyConfig.SinkholeSlumpDepth * (1f - MathUtils.SmoothStep(1f, AnomalyConfig.SinkholeSlumpRadii, r));
            var slumped = (int)MathF.Floor(Ground - slump);
            if (slumped >= height) return 0;
            height = slumped;
            return 1;
        }

        var floor = Floor;
        // The ledge: the outer ring of the wall over half the circle, stepping down as it goes round
        var turn = angle - LedgeAngle;
        turn -= MathF.Floor(turn / MathF.Tau) * MathF.Tau;
        if (d >= wall - AnomalyConfig.SinkholeLedgeWidth && turn <= MathF.PI)
            floor = (int)MathF.Floor(Ground - 3f - (Ground - Floor) * AnomalyConfig.SinkholeLedgeShare * turn / MathF.PI);
        height = Math.Min(height, floor);
        return 2;
    }
}
