using System;
using System.Collections.Generic;
using Xunit;

namespace VoxelEngine.Tests.Support;

/// <summary>The rule every round outline on the block grid keeps (<see cref="PixelCircle"/>), checked against any
/// set of cells round a center: the same in all eight octants, flat on its four sides, and going round from a side to
/// the diagonal its straight runs never grow.</summary>
internal static class PixelRound
{
    /// <summary>Asserts that the cells <paramref name="inside"/> accepts round (0, 0) form a pixel circle.</summary>
    internal static void AssertRound(Func<int, int, bool> inside, string what)
    {
        Assert.True(inside(0, 0), $"{what}: the center is outside");
        var radius = 0;
        while (inside(radius + 1, 0)) radius++;
        var widths = new int[radius + 2];
        for (var row = 0; row <= radius + 1; row++)
        {
            var width = -1;
            while (inside(width + 1, row)) width++;
            widths[row] = width;
        }
        // Solid rows, mirrored on both axes and across the diagonals
        for (var a = -radius - 1; a <= radius + 1; a++)
        for (var b = -radius - 1; b <= radius + 1; b++)
        {
            var expected = Math.Abs(a) <= widths[Math.Abs(b)];
            Assert.True(inside(a, b) == expected, $"{what}: {a},{b} breaks the rows' symmetry");
            Assert.True(inside(b, a) == expected, $"{what}: {a},{b} is not mirrored across the diagonal");
        }
        if (radius == 0) return;
        // The runs from a side to the diagonal: the side's own, then each row's past the row outside it
        var diagonal = radius;
        while (widths[diagonal] < diagonal) diagonal--;
        var runs = new List<int> { 2 * widths[radius] + 1 };
        for (var row = radius - 1; row > diagonal; row--) runs.Add(widths[row] - widths[row + 1]);
        var corner = diagonal - widths[diagonal + 1];
        if (corner > 0) runs.Add(corner);
        Assert.True(runs[0] >= 3, $"{what}: a single-block bump on its sides");
        for (var i = 1; i < runs.Count; i++)
        {
            Assert.True(runs[i] >= 1, $"{what}: two rows of one width before the diagonal ({string.Join(",", runs)})");
            Assert.True(runs[i] <= runs[i - 1], $"{what}: a run grows toward the diagonal ({string.Join(",", runs)})");
        }
    }
}
