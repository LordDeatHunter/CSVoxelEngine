using System.Collections.Generic;

namespace VoxelEngine.Tests.Support;

/// <summary>
/// Chunk columns in square rings round the origin column, nearest ring first, for a test that searches the
/// world for a site under the current seed: it stops at the nearest hit and generates each column once, where
/// a row-by-row sweep of a wide box walks far rows first and spills the column cache between them.
/// </summary>
internal static class ChunkColumnRings
{
    /// <summary>Every chunk column (cx, cz) with max(|cx|, |cz|) &lt;= <paramref name="maxRing"/>, ring by
    /// ring outward from (0, 0).</summary>
    public static IEnumerable<(int X, int Z)> Outward(int maxRing)
    {
        yield return (0, 0);
        for (var ring = 1; ring <= maxRing; ring++)
        for (var i = -ring; i < ring; i++)
        {
            yield return (i, -ring);
            yield return (ring, i);
            yield return (-i, ring);
            yield return (-ring, -i);
        }
    }
}
