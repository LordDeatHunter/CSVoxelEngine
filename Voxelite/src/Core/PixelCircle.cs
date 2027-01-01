using System;

namespace VoxelEngine.Core;

/// <summary>
/// Round outlines on the block grid: the disc of a whole <c>radius</c> round a center cell reaches half a block past
/// it (so its four sides are flat runs, never a single-block bump), and its outline's straight runs only shrink from a
/// side to the diagonal (7, 3, 2, 1, 1), the same in all eight octants. Every round part of a generated structure asks
/// here instead of comparing squared distances, so rings keep an even look and nested discs stay concentric.
/// </summary>
public static class PixelCircle
{
    /// <summary>The largest radius a disc may have.</summary>
    public const int MaxRadius = 96;

    // Per radius, the half width of every row from the center's (index 0) to the outermost (index radius)
    private static readonly int[][] HalfWidths = Build();

    /// <summary>Whether the cell (<paramref name="dx"/>, <paramref name="dz"/>) off the center lies in the disc.</summary>
    public static bool Contains(int radius, long dx, long dz)
    {
        if (dx < 0) dx = -dx;
        if (dz < 0) dz = -dz;
        return dx <= radius && dz <= radius && dx <= HalfWidths[radius][dz];
    }

    /// <summary>How far either side of the center line a row of the disc reaches, <paramref name="row"/> cells off the
    /// center (-1 past the disc).</summary>
    public static int HalfWidth(int radius, int row)
    {
        row = Math.Abs(row);
        return row > radius ? -1 : HalfWidths[radius][row];
    }

    private static int[][] Build()
    {
        var all = new int[MaxRadius + 1][];
        for (var radius = 0; radius <= MaxRadius; radius++) all[radius] = BuildOne(radius);
        return all;
    }

    private static int[] BuildOne(int radius)
    {
        // The true disc of radius + 0.5 round the center cell's middle
        var limit = (2L * radius + 1) * (2L * radius + 1);
        var widths = new int[radius + 1];
        for (var row = 0; row <= radius; row++)
        {
            var width = 0;
            while (4L * ((width + 1) * (width + 1) + row * row) <= limit) width++;
            widths[row] = width;
        }
        // The rows from the side down to the diagonal: each one's run past the row outside it. Sorted so they never
        // grow toward the diagonal (the true disc now and then gives 3, 1, 2, 1)
        var diagonal = radius;
        while (widths[diagonal] < diagonal) diagonal--;
        var runs = new int[radius - diagonal];
        for (var i = 0; i < runs.Length; i++)
            runs[i] = Math.Min(widths[radius - 1 - i], diagonal) - widths[radius - i];
        Array.Sort(runs);
        Array.Reverse(runs);
        for (var i = 0; i < runs.Length - 1; i++) widths[radius - 1 - i] = widths[radius - i] + runs[i];
        // Below the diagonal the outline is the same one turned a quarter: a row reaches as far as the rows above the
        // diagonal that still cover it
        for (var row = 0; row <= diagonal; row++)
        {
            var width = diagonal;
            while (width < radius && widths[width + 1] >= row) width++;
            widths[row] = width;
        }
        return widths;
    }
}
