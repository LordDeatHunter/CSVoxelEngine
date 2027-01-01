namespace VoxelEngine.Railway;

/// <summary>
/// One edge of the track graph: from node <see cref="NodeA"/> (leaving it on side <see cref="SignA"/>) to node
/// <see cref="NodeB"/> (leaving that one into the span on side <see cref="SignB"/>), its shape the
/// <see cref="Curve"/> the two nodes give, its <see cref="Look"/> and the rails it took to lay (and gives back when
/// it is broken). A distance along a span runs from A to B. GL-free.
/// </summary>
public sealed class TrackSpan(int id, int nodeA, int signA, int nodeB, int signB, TrackLook look, TrackCurve curve, int rails)
{
    public int Id { get; } = id;
    public int NodeA { get; } = nodeA;
    public int SignA { get; } = signA;
    public int NodeB { get; } = nodeB;
    public int SignB { get; } = signB;
    public TrackLook Look { get; } = look;
    public TrackCurve Curve { get; } = curve;

    /// <summary>The rails it took (what breaking it gives back).</summary>
    public int Rails { get; } = rails;

    /// <summary>Its length, in blocks.</summary>
    public float Length => Curve.Length;

    /// <summary>The node at end <paramref name="atB"/> (true for B), and the side of it the span hangs off.</summary>
    public (int Node, int Sign) EndOf(bool atB) => atB ? (NodeB, SignB) : (NodeA, SignA);

    /// <summary>The other node of the span.</summary>
    public int Other(int node) => node == NodeA ? NodeB : NodeA;
}
