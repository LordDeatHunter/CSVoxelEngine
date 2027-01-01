using System;
using System.Collections.Generic;

namespace VoxelEngine.Simulation.Arcana;

/// <summary>
/// Where an alembic's gas layers stand in its glass, GL-free (the arcana works pass draws them): the chamber inside the
/// panes of the glass half, in cell-local units of the lower cell, and each layer's height in proportion to its share of
/// the glass's capacity, never thinner than <see cref="MinLayerHeight"/> so a small layer still shows, the whole never
/// taller than the chamber. Also the stir's swirl: how far the column has turned at a moment of it.
/// </summary>
public static class GasLayout
{
    /// <summary>The chamber's floor (on the glass half's collar) and ceiling (under its cap), above the lower cell's floor.</summary>
    public const float Floor = 1f + 1f / 16f, Ceiling = 1f + 13f / 16f;

    /// <summary>The chamber's sides, inside the panes (which stand at 3/16 and 13/16).</summary>
    public const float Min = 3.3f / 16f, Max = 12.7f / 16f;

    /// <summary>The thinnest a layer is drawn: two texels at the block density.</summary>
    public const float MinLayerHeight = 1f / 16f;

    /// <summary>Each layer's (bottom, top) height for <paramref name="amounts"/> (bottom first) in a glass of
    /// <paramref name="capacity"/>.</summary>
    public static List<(float Bottom, float Top)> Heights(IReadOnlyList<int> amounts, int capacity)
    {
        var span = Ceiling - Floor;
        var heights = new float[amounts.Count];
        var sum = 0f;
        for (var i = 0; i < amounts.Count; i++)
        {
            heights[i] = MathF.Max(MinLayerHeight, span * amounts[i] / MathF.Max(1, capacity));
            sum += heights[i];
        }
        var scale = sum > span ? span / sum : 1f;
        var result = new List<(float, float)>(amounts.Count);
        var at = Floor;
        foreach (var h in heights)
        {
            result.Add((at, at + h * scale));
            at += h * scale;
        }
        return result;
    }

    /// <summary>The column's turn in radians <paramref name="seconds"/> into a stir's swirl: fast at first, easing to rest
    /// at <see cref="ArcanaWorksConfig.StirSwirlTurns"/> turns once the swirl is over.</summary>
    public static float SwirlAngle(float seconds)
    {
        var t = Math.Clamp(seconds / ArcanaWorksConfig.StirSwirlSeconds, 0f, 1f);
        var eased = 1f - (1f - t) * (1f - t) * (1f - t);
        return eased * ArcanaWorksConfig.StirSwirlTurns * MathF.Tau;
    }
}
