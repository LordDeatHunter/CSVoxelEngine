using System;
using System.Collections.Generic;

namespace VoxelEngine.WorldGen.Sky.Islands;

/// <summary>
/// What anything that stands on an organic island or hangs under one asks of its land: a level spot of some size, and
/// the underside of a column. Answered from the built body, so exact. A structure, a grove or a fall that comes later
/// asks here and never reads the lobes.
/// </summary>
public static class SkyIslandGround
{
    /// <summary>The spacing of the spots <see cref="TryFindLevel"/> weighs.</summary>
    internal const int LevelGrid = 3;

    /// <summary>
    /// A square of level ground on <paramref name="island"/>, <paramref name="half"/> columns round (<paramref name="x"/>,
    /// <paramref name="z"/>): every column of it is land under open sky, dry, and within <paramref name="maxStep"/> of the
    /// middle's <paramref name="top"/>. Of all the island's spots <paramref name="roll"/> picks one, so two features with
    /// rolls of their own rarely want the same. False when the island has none, and on an island without a plan (a
    /// landmass, or a Legacy world's).
    /// </summary>
    public static bool TryFindLevel(in SkyIsland island, int half, int maxStep, ulong roll, out int x, out int z, out int top)
    {
        (x, z, top) = (0, 0, 0);
        if (island.Plan is not { } plan) return false;
        var body = plan.Body;
        if (!body.TryLevel(half, maxStep, roll, out x, out z)) return false;
        body.TryTop(x, z, out var span);
        top = span.Top;
        return true;
    }

    /// <summary>
    /// The lowest cell of <paramref name="island"/> in column (<paramref name="x"/>, <paramref name="z"/>), open sky under
    /// it: where something hangs from. False off the island.
    /// </summary>
    public static bool TryUnderside(in SkyIsland island, int x, int z, out int bottom)
    {
        if (island.Plan is not { } plan) return SkyIslandGenerator.TryGetColumn(island, x, z, out bottom, out _);
        var spans = plan.Body.At(x, z);
        bottom = spans.IsEmpty ? 0 : spans[0].Bottom;
        return !spans.IsEmpty;
    }

    /// <summary>The spot <paramref name="roll"/> picks among a body's level ones, or null.</summary>
    internal static (int X, int Z)? PickLevel(SkyIslandBody body, int half, int maxStep, ulong roll)
    {
        var spots = new List<(int, int)>();
        for (var x = body.MinX + half; x <= body.MaxX - half; x += LevelGrid)
        for (var z = body.MinZ + half; z <= body.MaxZ - half; z += LevelGrid)
            if (IsLevel(body, x, z, half, maxStep)) spots.Add((x, z));
        return spots.Count == 0 ? null : spots[(int)(SplitMix64.Mix(roll) % (ulong)spots.Count)];
    }

    private static bool IsLevel(SkyIslandBody body, int x, int z, int half, int maxStep)
    {
        if (!body.TryTop(x, z, out var middle)) return false;
        // The corners first: most spots that fail do so there
        if (!Fits(body, x - half, z - half, middle, maxStep) || !Fits(body, x + half, z + half, middle, maxStep)
            || !Fits(body, x - half, z + half, middle, maxStep) || !Fits(body, x + half, z - half, middle, maxStep))
            return false;
        for (var dx = -half; dx <= half; dx++)
        for (var dz = -half; dz <= half; dz++)
            if (!Fits(body, x + dx, z + dz, middle, maxStep)) return false;
        return true;
    }

    private static bool Fits(SkyIslandBody body, int x, int z, in SkySpan middle, int maxStep) =>
        body.TryTop(x, z, out var span) && span.Water == span.Top && Math.Abs(span.Top - middle.Top) <= maxStep;
}
