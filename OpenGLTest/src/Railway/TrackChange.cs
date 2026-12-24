namespace VoxelEngine.Railway;

/// <summary>What a <see cref="TrackChange"/> did.</summary>
public enum TrackChangeKind : byte
{
    /// <summary>A span was laid (its two nodes with it).</summary>
    Added = 1,

    /// <summary>A span was taken out.</summary>
    Removed = 2,

    /// <summary>A switch was set.</summary>
    Switched = 3,
}

/// <summary>
/// One change of the authoritative <see cref="TrackGraph"/> its clients have to hear of
/// (<see cref="TrackGraph.Journal"/>, sent by <c>RailNetCodec</c>): a span laid, a span taken out, or a switch set
/// (<see cref="Id"/> the node, <see cref="Sign"/> its side, <see cref="Span"/> the span it is set to). GL-free.
/// </summary>
public readonly record struct TrackChange(TrackChangeKind Kind, int Id, int Sign = 0, int Span = 0)
{
    public static TrackChange Added(TrackSpan span) => new(TrackChangeKind.Added, span.Id);
    public static TrackChange Removed(int spanId) => new(TrackChangeKind.Removed, spanId);
    public static TrackChange Switched(int nodeId, int sign, int spanId) => new(TrackChangeKind.Switched, nodeId, sign, spanId);
}
