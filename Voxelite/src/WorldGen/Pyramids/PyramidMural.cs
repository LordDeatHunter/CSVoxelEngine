using VoxelEngine.Content.Structures;

namespace VoxelEngine.WorldGen.Pyramids;

/// <summary>
/// The painting beside the antechamber's doorway to the burial chamber, two blocks wide and two high, GL-free and pure: a
/// sandworm rearing at a dragonfly, which tells whoever comes for the pharaoh what the wing of one calls. Everybody walks
/// past it, the side wall's brazier lights it, and its four quarters stand the right way round whichever way the pyramid faces.
/// </summary>
internal static class PyramidMural
{
    /// <summary>Blocks across, and rows up.</summary>
    internal const int Size = 2;

    // Its first column across the wall, which leaves a plain brick between it and the doorway (its blocks are painted on every
    // side) and takes the place of that end's brazier, and its lower row, at eye height
    private const int FirstB = 1;
    private const int FirstRow = 2;

    /// <summary>The quarter that stands in room <paramref name="r"/>'s wall at its own (a, b, h), or
    /// <see cref="StructureCell.None"/>.</summary>
    internal static int CellAt(PyramidSite s, PyramidRoom r, int a, int b, int h)
    {
        if (r.Kind != PyramidRoomKind.Antechamber || a != r.Length) return StructureCell.None;
        var column = b - FirstB;
        var row = h - FirstRow;
        if ((uint)column >= Size || (uint)row >= Size) return StructureCell.None;

        // Whoever looks at the far wall looks along +a; +b runs to their right or left as the site is turned
        var (ahead, across) = (Toward(s, r, 1, 0), Toward(s, r, 0, 1));
        var rightward = across.X * -ahead.Z + across.Z * ahead.X > 0;
        var right = column == 1 == rightward;
        return PyramidPalette.MuralQuarter(top: row == 1, right);
    }

    private static (int X, int Z) Toward(PyramidSite s, PyramidRoom r, int da, int db)
    {
        var (u0, v0) = r.FromRoom(0, 0);
        var (u1, v1) = r.FromRoom(da, db);
        return s.DirectionToWorld(u1 - u0, v1 - v0);
    }
}
