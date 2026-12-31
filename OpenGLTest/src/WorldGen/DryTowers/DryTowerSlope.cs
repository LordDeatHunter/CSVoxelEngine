using System;
using System.Numerics;

namespace VoxelEngine.WorldGen.DryTowers;

/// <summary>
/// The scree slope's shape round its row's center: how far it runs toward each side (longest in front, a little longer past
/// the row's high end), how high it stands at the feet along the row, and the cones of debris out of the clefts. A pure value.
/// </summary>
/// <param name="Axis">The unit direction along the row toward its high end.</param>
/// <param name="FrontSide">1 or -1: the side of the row the long slope lies on.</param>
/// <param name="HalfRow">Half the row's length.</param>
/// <param name="Clefts">Where along the row the clefts open.</param>
internal sealed record DryTowerSlope(Vector2 Axis, float FrontSide, float HalfRow, float Shoulder, float LowEnd, float Front, float Back,
    float Sag, float[] Clefts)
{
    /// <summary>The slope's longest run.</summary>
    internal float Longest => Front * (1f + DryTowerConfig.HighEndStretch);

    /// <summary>The slope's run from the towers' feet toward (dx, dz) from the center.</summary>
    internal float LengthToward(float dx, float dz)
    {
        Local(dx, dz, out var along, out var ahead);
        var far = MathF.Max(1f, MathF.Sqrt(along * along + ahead * ahead));
        var up = MathF.Max(0f, along / far);
        return MathUtils.Lerp(Back, Front, 0.5f + 0.5f * ahead / far) * (1f + DryTowerConfig.HighEndStretch * up * up);
    }

    /// <summary>The slope's height over the land at the towers' feet, <paramref name="along"/> the row from its center.</summary>
    internal float FootAt(float along) =>
        Shoulder * MathUtils.Lerp(LowEnd, 1f, MathUtils.SmoothStep(-HalfRow, HalfRow, along));

    /// <summary><see cref="FootAt"/> at (dx, dz) from the center.</summary>
    internal float FootAt(float dx, float dz) => FootAt(dx * Axis.X + dz * Axis.Y);

    /// <summary>The rise at (dx, dz) from the center, <paramref name="down"/> the slope and <paramref name="distance"/>
    /// blocks from the nearest foot.</summary>
    internal float RiseAt(float dx, float dz, float down, float distance)
    {
        Local(dx, dz, out var along, out _);
        var fade = 1f - down;
        var rise = FootAt(along) * MathF.Pow(fade, Sag);
        var width = DryTowerConfig.FanWidth + DryTowerConfig.FanSpread * distance;
        var start = MathF.Min(1f, distance / 8f);
        foreach (var cleft in Clefts)
        {
            var off = (along - cleft) / width;
            if (off * off < 6f) rise += DryTowerConfig.FanHeight * start * fade * fade * MathF.Exp(-off * off);
        }
        return rise;
    }

    private void Local(float dx, float dz, out float along, out float ahead)
    {
        along = dx * Axis.X + dz * Axis.Y;
        ahead = FrontSide * (dz * Axis.X - dx * Axis.Y);
    }
}
