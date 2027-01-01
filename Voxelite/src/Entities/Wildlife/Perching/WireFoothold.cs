using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Electricity;

namespace VoxelEngine.Entities.Wildlife.Perching;

/// <summary>A seat on top of a hanging wire, somewhere along its sag: a perch with no block under it. Gone once the wire is
/// taken down or its chunk unloads.</summary>
internal sealed record WireFoothold(WireGraph Graph, WireSpan Span, Vector3 Point, float Across) : Foothold(Point)
{
    /// <inheritdoc />
    public override bool Holds(ChunkManager chunks)
    {
        var (x, y, z) = Point.BlockCell();
        return ReferenceEquals(Graph.Span(Span.Id), Span) && chunks.ChunkAt(x, y, z) != null;
    }

    /// <inheritdoc />
    public override float? Yaw => Across;
}
