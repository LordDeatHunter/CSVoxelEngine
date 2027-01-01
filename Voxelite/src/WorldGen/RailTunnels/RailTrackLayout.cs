using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.Railway;

namespace VoxelEngine.WorldGen.RailTunnels;

/// <summary>
/// The old railways' track for <see cref="TrackGenerator.Layout"/>: the spans that start in a chunk column, from every
/// line (its missing spans left out) and station whose box reaches it. Pure and thread-safe, a function of the column
/// and the seed, so the authoritative world lays each span once, joined at shared ends to its neighbors.
/// </summary>
public static class RailTrackLayout
{
    /// <summary>The generated spans starting in chunk column (<paramref name="chunkX"/>, <paramref name="chunkZ"/>).</summary>
    public static IReadOnlyList<GeneratedSpan> SpansAt(int chunkX, int chunkZ)
    {
        if (!RailNodes.Active) return [];
        var worldX0 = chunkX << Chunk.SizeShift;
        var worldZ0 = chunkZ << Chunk.SizeShift;
        List<GeneratedSpan>? spans = null;
        foreach (var link in RailLinks.Near(worldX0, worldZ0, int.MinValue, int.MaxValue))
            for (var k = 0; k < link.Spans.Length; k++)
                if (!link.Missing[k] && StartsIn(link.Spans[k], chunkX, chunkZ))
                    (spans ??= []).Add(link.Spans[k]);
        foreach (var (cx, cz) in RailNodes.CellsNear(worldX0, worldZ0))
        {
            if (!RailNodes.TryGetStation(cx, cz, out var node, out var links)) continue;
            foreach (var span in StationLayout.Spans(node, links))
                if (StartsIn(span, chunkX, chunkZ))
                    (spans ??= []).Add(span);
        }
        return spans ?? (IReadOnlyList<GeneratedSpan>)[];
    }

    private static bool StartsIn(GeneratedSpan span, int chunkX, int chunkZ) =>
        ((int)MathF.Floor(span.Start.X) >> Chunk.SizeShift) == chunkX
        && ((int)MathF.Floor(span.Start.Z) >> Chunk.SizeShift) == chunkZ;
}
