using System;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Player.Riding;

/// <summary>
/// A free place for a body to stand near a point: a rider getting off its mount, a tamed animal turning up beside its
/// owner. It tries rings round the point, nearest first, each at a few heights from above to below, and takes the
/// first spot where the body's box (<paramref name="halfExtents"/> about its center) overlaps no solid cell, all its
/// cells are loaded, and solid ground lies right under its feet. GL-free; main thread only.
/// </summary>
public static class StandingSpot
{
    // How far out the rings reach beyond the start distance, and how many spots each ring tries
    private const int Rings = 3;
    private const int Directions = 8;
    private const float RingStep = 0.75f;

    // The heights tried at each spot, from a step up to a short drop
    private static readonly int[] Heights = [0, 1, -1, 2, -2, -UsualDrop];
    private const int UsualDrop = 3;

    /// <summary>
    /// The center of a free standing spot for a body of <paramref name="halfExtents"/> around the feet point
    /// <paramref name="feet"/>, at least <paramref name="minDistance"/> out, the first direction tried being
    /// <paramref name="preferred"/> (horizontal; zero for any); false when none is free within reach. The ground may lie
    /// up to <paramref name="drop"/> blocks under the feet.
    /// </summary>
    public static bool TryFind(Vector3 feet, float minDistance, Vector3 preferred, Vector3 halfExtents, ChunkManager chunks,
        out Vector3 center, int drop = UsualDrop)
    {
        var start = MathF.Atan2(preferred.Z, preferred.X);
        if (preferred.LengthSquared() < 1e-6f) start = 0f;
        for (var ring = 0; ring < Rings; ring++)
        {
            var distance = minDistance + ring * RingStep;
            for (var d = 0; d < Directions; d++)
            {
                // Alternate sides of the preferred direction: 0, +1, -1, +2, -2 ...
                var step = (d + 1) / 2 * (d % 2 == 0 ? -1 : 1);
                var angle = start + step * MathF.Tau / Directions;
                var x = feet.X + MathF.Cos(angle) * distance;
                var z = feet.Z + MathF.Sin(angle) * distance;
                for (var h = 0; h < Heights.Length + drop - UsualDrop; h++)
                {
                    var dy = h < Heights.Length ? Heights[h] : -(UsualDrop + 1 + h - Heights.Length);
                    var floorY = MathF.Floor(feet.Y) + dy;
                    var candidate = new Vector3(x, floorY + halfExtents.Y + 0.01f, z);
                    if (Fits(candidate, halfExtents, chunks))
                    {
                        center = candidate;
                        return true;
                    }
                }
            }
        }

        center = default;
        return false;
    }

    /// <summary>Whether a body of <paramref name="halfExtents"/> centered at <paramref name="center"/> stands free there:
    /// loaded, clear of every solid cell, on solid ground.</summary>
    public static bool Fits(Vector3 center, Vector3 halfExtents, ChunkManager chunks)
    {
        var feetY = center.Y - halfExtents.Y;
        var (x, y, z) = new Vector3(center.X, feetY - 0.5f, center.Z).BlockCell();
        if (!chunks.TryGetCell(x, y, z, out var below, out _) || !BlockType.IsSolid(below)) return false;
        var (tx, ty, tz) = new Vector3(center.X, center.Y + halfExtents.Y, center.Z).BlockCell();
        if (chunks.ChunkAt(tx, ty, tz) == null) return false;
        return !BoxSweep.IsColliding(center, halfExtents, chunks);
    }
}
