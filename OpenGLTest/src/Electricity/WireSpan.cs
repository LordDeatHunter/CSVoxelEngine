namespace VoxelEngine.Electricity;

/// <summary>One wire hung between two connectors: its id, the cells it is tied to, the item it was hung from and the line
/// it hangs in. It never changes once hung.</summary>
public sealed record WireSpan(int Id, (int X, int Y, int Z) A, (int X, int Y, int Z) B, ushort ItemId, WireCurve Curve)
{
    /// <summary>Wire items it was paid with, which come back when it is taken down.</summary>
    public int Items => WireRules.ItemsFor(Curve.Length);

    /// <summary>The cell at the other end from <paramref name="cell"/>.</summary>
    public (int X, int Y, int Z) Other((int X, int Y, int Z) cell) => cell == A ? B : A;
}
