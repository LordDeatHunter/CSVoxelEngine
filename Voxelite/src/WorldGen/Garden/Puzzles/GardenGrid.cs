namespace VoxelEngine.WorldGen.Garden.Puzzles;

/// <summary>
/// A rectangle of columns read as somebody walks over it: its rows lie one behind the other along <paramref name="Side"/>
/// (<see cref="GardenLink.Side"/>), its columns from left to right.
/// </summary>
internal readonly record struct GardenGrid(GardenBox Box, int Side)
{
    /// <summary>How many rows it is long and how many columns wide.</summary>
    internal int Rows => (Side & 1) == 0 ? Box.Width : Box.Depth;
    internal int Columns => (Side & 1) == 0 ? Box.Depth : Box.Width;

    /// <summary>The grid of <paramref name="rows"/> by <paramref name="columns"/> in the middle of
    /// <paramref name="area"/>.</summary>
    internal static GardenGrid Centered(GardenBox area, int side, int rows, int columns)
    {
        var (width, depth) = (side & 1) == 0 ? (rows, columns) : (columns, rows);
        var u = area.U0 + (area.Width - width) / 2;
        var v = area.V0 + (area.Depth - depth) / 2;
        return new GardenGrid(new GardenBox(u, v, u + width - 1, v + depth - 1), side);
    }

    /// <summary>Whether <paramref name="area"/> holds a grid of that size laid along <paramref name="side"/>.</summary>
    internal static bool FitsIn(GardenBox area, int side, int rows, int columns) =>
        (side & 1) == 0 ? area.Width >= rows && area.Depth >= columns : area.Depth >= rows && area.Width >= columns;

    /// <summary>The local cell at <paramref name="row"/> and <paramref name="column"/> in the world row
    /// <paramref name="y"/>.</summary>
    internal GardenCell CellAt(int row, int column, int y)
    {
        var (u, v) = ColumnAt(row, column);
        return new GardenCell(u, y, v);
    }

    /// <summary>The local column at <paramref name="row"/> and <paramref name="column"/>, which may lie off the grid: row -1
    /// is the one before the first.</summary>
    internal (int U, int V) ColumnAt(int row, int column)
    {
        var (du, dv) = new GardenFace(Box, Side).Outward;
        var (ru, rv) = GardenPanel.RightOf(du, dv);
        return ((du + ru > 0 ? Box.U0 : Box.U1) + du * row + ru * column, (dv + rv > 0 ? Box.V0 : Box.V1) + dv * row + rv * column);
    }
}
