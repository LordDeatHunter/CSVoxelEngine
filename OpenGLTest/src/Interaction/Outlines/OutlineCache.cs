using System.Collections.Generic;

namespace VoxelEngine.Interaction.Outlines;

/// <summary>GL-free: the segments of the last outline asked for, built again only when its shape or growth changes, since
/// the crosshair rests on one object for many frames.</summary>
internal sealed class OutlineCache
{
    private readonly List<HitboxUnionEdges.Segment> _segments = [];
    private OutlineShape _shape;
    private float _pad = float.NaN;

    /// <summary>The segments of <paramref name="shape"/> grown by <paramref name="pad"/>, valid until the next call.</summary>
    internal List<HitboxUnionEdges.Segment> SegmentsOf(in OutlineShape shape, float pad)
    {
        if (_pad == pad && _shape.Matches(shape)) return _segments;
        _shape = shape;
        _pad = pad;
        shape.Build(pad, _segments);
        return _segments;
    }
}
