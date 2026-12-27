using System;
using System.Collections.Generic;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Ranges;

/// <summary>Looks for rock that hangs loose in the final columns of a mountain: under its hollows, over its trails.</summary>
internal static class LooseRock
{
    /// <summary>Fills the rock of a box round (<paramref name="centerX"/>, <paramref name="centerZ"/>) from its bottom row:
    /// what is left is loose, unless it runs out of the box.</summary>
    internal static void AssertNone(int centerX, int centerZ)
    {
        const int side = 96, rows = TrailRangeConfig.CeilingHeight + 8;
        var rock = new bool[side * side * rows];
        for (var i = 0; i < side; i++)
        for (var j = 0; j < side; j++)
        {
            int x = centerX - side / 2 + i, z = centerZ - side / 2 + j;
            var column = ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift);
            var at = Index(x, z);
            for (var y = 0; y <= Math.Min(column.Heights[at], rows - 1); y++)
            {
                var row = column.Funky is { } funky && funky.Solid[at] != UInt128.Zero ? y - funky.Base[at] : -1;
                rock[(i * side + j) * rows + y] = row < 0 || (column.Funky!.Solid[at] >> row & 1) == 1;
            }
        }
        var open = new Stack<int>();
        void Reach(int cell)
        {
            if (!rock[cell]) return;
            rock[cell] = false;
            open.Push(cell);
        }
        for (var c = 0; c < side * side; c++)
        {
            Reach(c * rows);
            if (c / side is not (0 or side - 1) && c % side is not (0 or side - 1)) continue;
            for (var y = 1; y < rows; y++) Reach(c * rows + y);
        }
        while (open.TryPop(out var cell))
        {
            var y = cell % rows;
            var c = cell / rows;
            if (y > 0) Reach(cell - 1);
            if (y < rows - 1) Reach(cell + 1);
            if (c % side > 0) Reach(cell - rows);
            if (c % side < side - 1) Reach(cell + rows);
            if (c >= side) Reach(cell - side * rows);
            if (c < side * (side - 1)) Reach(cell + side * rows);
        }
        var loose = Array.IndexOf(rock, true);
        Assert.True(loose < 0, $"loose rock at {centerX - side / 2 + loose / rows / side}, {loose % rows}, "
                               + $"{centerZ - side / 2 + loose / rows % side}");
    }

    private static int Index(int x, int z) => ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask);
}
