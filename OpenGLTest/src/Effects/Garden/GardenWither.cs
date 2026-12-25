using System;
using System.Numerics;

namespace VoxelEngine.Effects.Garden;

/// <summary>
/// How the leaves of a garden gate wither, GL-free: ring by ring outward from the heart, each cell first browning, then
/// curling up about an axis of its own while it sags and shrinks to nothing. Run backward it is thorn vines growing over a
/// doorway. The cells are drawn from the gate block's own model (<c>GardenPass</c>); this only moves them.
/// </summary>
internal static class GardenWither
{
    // The share of a cell's withering spent turning brown before it curls up
    private const float BrownShare = 0.35f;
    private const float MaxTurn = 1.35f;
    private const float Sag = 0.22f;
    // Dead leaves, linear, and the most of them mixed into the leaves' own color
    private static readonly Vector3 DeadLeaf = new(0.20f, 0.085f, 0.022f);
    private const float DeadShare = 0.82f;

    /// <summary>The ring of the gate cell in column <paramref name="across"/> (-1 to 1) and row <paramref name="row"/>
    /// (from 1): 0 the heart, 1 the cells beside it, 2 the corners.</summary>
    internal static int RingOf(int across, int row) => Math.Abs(across) + Math.Abs(row - 2);

    /// <summary>How far a cell that starts to wither at <paramref name="start"/> is at <paramref name="time"/>: 0 whole, 1
    /// gone.</summary>
    internal static float Progress(float time, float start) => MathUtils.Clamp01((time - start) / GardenPlayConfig.GateCellSeconds);

    /// <summary>The pose of a cell <paramref name="progress"/> withered, about its own middle; <paramref name="seed"/>
    /// tells the cells apart.</summary>
    internal static Matrix4x4 PoseOf(float progress, int seed)
    {
        if (progress <= 0f) return Matrix4x4.Identity;
        // A shiver while it browns
        var shiver = MathF.Sin(progress * 60f + seed) * 0.02f * MathF.Min(1f, progress / BrownShare) * (1f - progress);
        var curl = MathUtils.Clamp01((progress - BrownShare) / (1f - BrownShare));
        curl = curl * curl * (3f - 2f * curl);
        var axis = Vector3.Normalize(new Vector3(MathF.Sin(seed * 2.4f), 0.35f, MathF.Cos(seed * 1.7f)));
        // The leaves roll up sideways before they give in height
        var scale = new Vector3(1f - curl, 1f - curl * curl, 1f - curl);
        return Matrix4x4.CreateScale(scale)
               * Matrix4x4.CreateFromAxisAngle(axis, MaxTurn * curl)
               * Matrix4x4.CreateTranslation(shiver, -Sag * curl, 0f);
    }

    /// <summary>The dead brown mixed into a cell's color (a linear color and its share).</summary>
    internal static Vector4 BrownOf(float progress) =>
        progress <= 0f ? Vector4.Zero : new Vector4(DeadLeaf, DeadShare * MathF.Min(1f, progress / BrownShare));
}
