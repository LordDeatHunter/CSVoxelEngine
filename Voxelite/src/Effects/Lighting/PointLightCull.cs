using System;
using System.Numerics;
using VoxelEngine.Data;

namespace VoxelEngine.Effects.Lighting;

/// <summary>
/// Drops the fire point lights a view cannot see the light of, before they reach the world shader, whose every
/// fragment loops over the uploaded lights (PERF.md F45: eight far outpost lanterns cost the opaque pass ~2 ms on a
/// Quadro T1000). A fire light reaches only <c>uFireLightRange</c> blocks: past it the shader's range window is
/// exactly 0, so its term adds exactly nothing. A light whose reach box lies outside the view frustum (the same
/// test the chunk draws take, <see cref="Frustum.MayDrawBox"/>, which leaves the near plane to the side planes) and
/// whose reach misses the eye's surroundings can light no drawn fragment, and dropping it leaves every pixel as it
/// was. The strobes of primed blocks ahead of the fires have no range window and are always kept. GL-free and allocation-free.
/// </summary>
public static class PointLightCull
{
    /// <summary>How far past the range a reach box is grown: float slack between this test and the GPU's
    /// interpolated fragment positions, kept well clear of it.</summary>
    public const float ReachSlackBlocks = 0.5f;

    /// <summary>A fire within its range plus this of the eye is always kept: what is drawn with a view of its own
    /// around the eye (the first-person hand and held item) lies inside it.</summary>
    public const float EyeReachBlocks = 4f;

    /// <summary>
    /// Copies the lights of <paramref name="positions"/>/<paramref name="colors"/> (the first <paramref name="count"/>,
    /// explosive strobes before <paramref name="fireStart"/>, fires from it on) that may light something
    /// <paramref name="view"/> draws into <paramref name="keptPositions"/>/<paramref name="keptColors"/>, in their
    /// order, zeroes the rest of those spans and returns how many it kept; <paramref name="keptFireStart"/> is the
    /// first kept fire's index. A <paramref name="fireRange"/> of 0 or less means the fires have no range window,
    /// so all are kept.
    /// </summary>
    public static int Compact(ReadOnlySpan<Vector3> positions, ReadOnlySpan<Vector3> colors, int count, int fireStart,
        float fireRange, in Frustum view, Vector3 eye, Span<Vector3> keptPositions, Span<Vector3> keptColors,
        out int keptFireStart)
    {
        var kept = 0;
        keptFireStart = 0;
        for (var i = 0; i < count; i++)
        {
            if (i == fireStart) keptFireStart = kept;
            if (i >= fireStart && fireRange > 0f && !MayLight(positions[i], fireRange, view, eye)) continue;

            keptPositions[kept] = positions[i];
            keptColors[kept] = colors[i];
            kept++;
        }
        if (fireStart >= count) keptFireStart = kept;

        keptPositions[kept..].Clear();
        keptColors[kept..].Clear();
        return kept;
    }

    private static bool MayLight(Vector3 light, float range, in Frustum view, Vector3 eye)
    {
        var reach = range + ReachSlackBlocks;
        var nearEye = reach + EyeReachBlocks;
        if (Vector3.DistanceSquared(light, eye) <= nearEye * nearEye) return true;
        return view.MayDrawBox(light - new Vector3(reach), light + new Vector3(reach));
    }
}
