namespace VoxelEngine.WorldGen.Garden;

/// <summary>
/// One wall of a garden's box as somebody inside sees it: the side it is on (<see cref="GardenLink.Side"/>) and the
/// columns in and before it. A place on the wall is a column <c>across</c> (a v on the sides 0 and 2, a u on 1 and 3) and a
/// <c>depth</c>: 0 is the wall's first cell, 1 the one behind it, -1 the edge column of the inside.
/// </summary>
public readonly record struct GardenFace(GardenBox Box, int Side)
{
    /// <summary>The way out through the wall, in the garden's frame: where somebody looking at it looks.</summary>
    public (int DU, int DV) Outward => Side switch { 0 => (1, 0), 1 => (0, 1), 2 => (-1, 0), _ => (0, -1) };

    /// <summary>The way back in from the wall: where what hangs on it faces.</summary>
    public (int DU, int DV) Inward => (-Outward.DU, -Outward.DV);

    /// <summary>How <c>across</c> changes from left to right for somebody looking at the wall.</summary>
    public int Rightward => Side is 0 or 3 ? 1 : -1;

    /// <summary>The first and last column across the wall.</summary>
    public (int From, int To) Span => Box.Span(Side);

    /// <summary>The local column <paramref name="depth"/> cells into the wall at <paramref name="across"/>.</summary>
    public (int U, int V) ColumnAt(int depth, int across) => Side switch
    {
        0 => (Box.U1 + 1 + depth, across),
        1 => (across, Box.V1 + 1 + depth),
        2 => (Box.U0 - 1 - depth, across),
        _ => (across, Box.V0 - 1 - depth),
    };

    /// <summary>Where the local column lies on the wall: the inverse of <see cref="ColumnAt"/>.</summary>
    internal (int Depth, int Across) Locate(int u, int v) => Side switch
    {
        0 => (u - Box.U1 - 1, v),
        1 => (v - Box.V1 - 1, u),
        2 => (Box.U0 - 1 - u, v),
        _ => (Box.V0 - 1 - v, u),
    };
}
