using System.Collections.Generic;

namespace VoxelEngine.WorldGen.Sky.Islands;

/// <summary>
/// The connected parts of an island given as columns of spans: two spans touch where neighboring columns share a row. The
/// builder and whatever carves a finished body keep the biggest part alone, so nothing ever floats beside an island.
/// </summary>
internal static class SkySpanParts
{
    /// <summary>Drops every span that is not part of the biggest body. Column (x, z) is <c>x * sizeZ + z</c>, and its spans
    /// are <c>spans[first[column] .. first[column + 1]]</c>.</summary>
    internal static void KeepLargest(int sizeX, int sizeZ, int[] first, ref List<SkySpan> spans)
    {
        var parent = new int[spans.Count];
        for (var i = 0; i < parent.Length; i++) parent[i] = i;
        var columns = sizeX * sizeZ;
        for (var column = 0; column < columns; column++)
        {
            if (first[column] == first[column + 1]) continue;
            if (column % sizeZ != 0) Link(first, spans, parent, column, column - 1);
            if (column >= sizeZ) Link(first, spans, parent, column, column - sizeZ);
        }

        var cells = new int[spans.Count];
        var best = 0;
        for (var i = 0; i < parent.Length; i++)
        {
            var root = Root(parent, i);
            cells[root] += spans[i].Top - spans[i].Bottom + 1;
            if (cells[root] > cells[best]) best = root;
        }

        var kept = new List<SkySpan>(spans.Count);
        for (var column = 0; column < columns; column++)
        {
            var from = first[column];
            first[column] = kept.Count;
            for (var i = from; i < first[column + 1]; i++)
                if (Root(parent, i) == best) kept.Add(spans[i]);
        }

        first[^1] = kept.Count;
        spans = kept;
    }

    private static void Link(int[] first, List<SkySpan> spans, int[] parent, int a, int b)
    {
        for (var i = first[a]; i < first[a + 1]; i++)
        for (var j = first[b]; j < first[b + 1]; j++)
            if (spans[i].Bottom <= spans[j].Top && spans[j].Bottom <= spans[i].Top)
                parent[Root(parent, i)] = Root(parent, j);
    }

    private static int Root(int[] parent, int i)
    {
        while (parent[i] != i) i = parent[i] = parent[parent[i]];
        return i;
    }
}
