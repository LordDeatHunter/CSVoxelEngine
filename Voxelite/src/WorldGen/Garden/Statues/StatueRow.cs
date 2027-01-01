using System;
using System.Linq;

namespace VoxelEngine.WorldGen.Garden.Statues;

/// <summary>
/// Finds room for statues standing in a row along a wall of a space, facing in: as far apart as they fit, against a wall
/// without a doorway where there is one, and never in a doorway's lane. Pure.
/// </summary>
internal static class StatueRow
{
    private const int WidestStep = 3;

    /// <summary>The columns of <paramref name="count"/> statues along one wall of <paramref name="space"/>, and the local yaw
    /// they face in with. The row one column off the free area's edge clears every lane, so it always finds one.</summary>
    internal static ((int U, int V)[] Columns, float Yaw) Find(GardenLayout layout, GardenSpace space, int count, ulong hash) =>
        TryFind(layout, space, count, hash, static (_, _) => true)
        ?? throw new InvalidOperationException($"No wall of space {space.Index} has room for {count} statues.");

    /// <summary><see cref="Find"/> among the columns <paramref name="isOpen"/> allows, or null when no wall has the
    /// room.</summary>
    internal static ((int U, int V)[] Columns, float Yaw)? TryFind(GardenLayout layout, GardenSpace space, int count, ulong hash,
        Func<int, int, bool> isOpen)
    {
        var first = (int)(hash & 3);
        var sides = Enumerable.Range(0, 4).Select(k => (first + k) & 3).OrderBy(side => HasDoorway(layout, space, side)).ToArray();
        for (var step = WidestStep; step >= 1; step--)
        for (var back = 0; back <= 1; back++)
            foreach (var side in sides)
                if (TryAlong(layout, space, side, back, step, count, isOpen) is { } columns)
                    return (columns, YawFrom(side));
        return null;
    }

    private static bool HasDoorway(GardenLayout layout, GardenSpace space, int side) =>
        layout.LinksOf(space.Index).Any(link => (link.A == space.Index ? link.Side : link.Side ^ 2) == side);

    // The way in from a side: 0 +u, 1 +v, 2 -u, 3 -v, as GardenLink.Side
    private static float YawFrom(int side) => side switch
    {
        0 => StatueBody.YawOf(-1f, 0f),
        1 => StatueBody.YawOf(0f, -1f),
        2 => StatueBody.YawOf(1f, 0f),
        _ => StatueBody.YawOf(0f, 1f),
    };

    // The row nearest the wall's middle that fits, or null
    private static (int U, int V)[]? TryAlong(GardenLayout layout, GardenSpace space, int side, int back, int step, int count,
        Func<int, int, bool> isOpen)
    {
        var area = space.FreeArea;
        var (from, to) = area.Span(side);
        var length = (count - 1) * step;
        var middle = (from + to - length) >> 1;
        for (var i = 0; i <= 2 * (to - from); i++)
        {
            var start = middle + ((i & 1) == 0 ? i / 2 : -(i + 1) / 2);
            if (start < from || start + length > to) continue;
            var columns = new (int U, int V)[count];
            var clear = true;
            for (var n = 0; n < count && clear; n++)
            {
                var along = start + n * step;
                columns[n] = side switch
                {
                    0 => (area.U1 - back, along),
                    1 => (along, area.V1 - back),
                    2 => (area.U0 + back, along),
                    _ => (along, area.V0 + back),
                };
                clear = !GardenDressing.IsDoorLane(layout, space, columns[n].U, columns[n].V, margin: 1)
                        && isOpen(columns[n].U, columns[n].V);
            }
            if (clear) return columns;
        }
        return null;
    }
}
