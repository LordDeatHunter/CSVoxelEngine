namespace VoxelEngine.WorldGen.Pyramids;

/// <summary>
/// One accepted desert pyramid (<see cref="PyramidPlacement"/>): its cell, center column, base row and half-width, its
/// step count, which face holds the entrance and which side the dune buries, and the dungeon laid inside it
/// (<see cref="Layout"/>). Coordinates inside the pyramid are read in its own frame (<see cref="ToLocal"/>): <c>u</c> runs
/// in from the entrance face (the face lies at <c>u = -HalfWidth</c>), <c>v</c> across it. Immutable and pure: every value
/// is a function of (cell, seed), so a chunk anywhere on the footprint finds the same site.
/// </summary>
public sealed class PyramidSite
{
    internal PyramidSite(int cellX, int cellZ, int centerX, int centerZ, int baseY, int halfWidth, int entrance,
        int sunkSide, ulong hash)
    {
        CellX = cellX;
        CellZ = cellZ;
        CenterX = centerX;
        CenterZ = centerZ;
        BaseY = baseY;
        HalfWidth = halfWidth;
        Tiers = (halfWidth - PyramidConfig.SummitHalfWidth) / PyramidConfig.TierInset + 1;
        Entrance = entrance;
        SunkSide = sunkSide;
        Hash = hash;
        (InX, InZ) = entrance switch { 0 => (0, 1), 1 => (-1, 0), 2 => (0, -1), _ => (1, 0) };
        Layout = PyramidLayoutBuilder.Build(this);
    }

    /// <summary>The placement cell, the site's key in saves and on the wire.</summary>
    public int CellX { get; }
    public int CellZ { get; }

    /// <summary>The center column.</summary>
    public int CenterX { get; }
    public int CenterZ { get; }

    /// <summary>The base row: the lowest step's bottom and the ground floor's floor.</summary>
    public int BaseY { get; }

    /// <summary>Half the base's width (Chebyshev, so the base is <c>2 HalfWidth + 1</c> square).</summary>
    public int HalfWidth { get; }

    /// <summary>How many steps the faces climb.</summary>
    public int Tiers { get; }

    /// <summary>The entrance face: 0 north (-z), 1 east (+x), 2 south (+z), 3 west (-x).</summary>
    public int Entrance { get; }

    /// <summary>The side the dune bank buries, in the local frame: 0 the back (+u), 1 the left (-v), 2 the right (+v).</summary>
    public int SunkSide { get; }

    /// <summary>The cell's hash, from which every later roll (the layout, the dressing) is drawn.</summary>
    public ulong Hash { get; }

    /// <summary>The world direction pointing in through the entrance (the local +u).</summary>
    public int InX { get; }
    public int InZ { get; }

    /// <summary>The dungeon inside.</summary>
    public PyramidLayout Layout { get; }

    private PyramidFeatures? _features;

    /// <summary>The places the pyramid's living side needs (its sarcophagi, throne and seal), worked out on first use;
    /// main thread only.</summary>
    public PyramidFeatures Features => _features ??= new PyramidFeatures(this);

    /// <summary>The topmost row of the summit.</summary>
    public int TopY => BaseY + Tiers * PyramidConfig.TierHeight - 1;

    /// <summary>The pyramid's height over its base.</summary>
    public int Height => Tiers * PyramidConfig.TierHeight;

    /// <summary>The lowest row the site writes: the crypt's floor and its shell under it.</summary>
    public int BottomY => BaseY - PyramidConfig.CryptDepth - 2;

    /// <summary>The highest row the site writes: the summit, or the portico's lintel when that is taller.</summary>
    public int WriteTopY => System.Math.Max(TopY, BaseY + PyramidShape.LintelRise) + PyramidConfig.ClearRowsAbove;

    /// <summary>How far from the center the site shapes the ground (the dune bank and the approach included).</summary>
    public int Reach => HalfWidth + System.Math.Max(PyramidConfig.DuneLength, PyramidShape.PorchDepth + PyramidConfig.ApproachLength) + 2;

    public int MinX => CenterX - Reach;
    public int MaxX => CenterX + Reach;
    public int MinZ => CenterZ - Reach;
    public int MaxZ => CenterZ + Reach;

    /// <summary>The local frame's (u, v) of world column (<paramref name="x"/>, <paramref name="z"/>).</summary>
    public (int U, int V) ToLocal(int x, int z)
    {
        var dx = x - CenterX;
        var dz = z - CenterZ;
        return (dx * InX + dz * InZ, -dx * InZ + dz * InX);
    }

    /// <summary>The world column of the local (<paramref name="u"/>, <paramref name="v"/>).</summary>
    public (int X, int Z) ToWorld(int u, int v) => (CenterX + u * InX - v * InZ, CenterZ + u * InZ + v * InX);

    /// <summary>The world direction of a local direction (<paramref name="du"/>, <paramref name="dv"/>).</summary>
    public (int X, int Z) DirectionToWorld(int du, int dv) => (du * InX - dv * InZ, du * InZ + dv * InX);

    /// <summary>The column at the mouth of the entrance tunnel, on the entrance face: where the map marks it.</summary>
    public (int X, int Z) EntranceMouth => ToWorld(-HalfWidth - 1, 0);

    /// <summary>The site's key: its placement cell.</summary>
    public (int CellX, int CellZ) Key => (CellX, CellZ);

    /// <summary>Whether world column (<paramref name="x"/>, <paramref name="z"/>) lies on the base (the bricks' footprint).</summary>
    public bool OnFootprint(int x, int z) =>
        System.Math.Abs(x - CenterX) <= HalfWidth && System.Math.Abs(z - CenterZ) <= HalfWidth;

    /// <summary>Whether a world cell lies in the pyramid's own volume, the one its lock covers: over the footprint from the
    /// crypt's shell to the summit, or in the portico.</summary>
    public bool Holds(int x, int y, int z)
    {
        if (y < BottomY || y > System.Math.Max(TopY, BaseY + PyramidShape.LintelRise)) return false;
        if (OnFootprint(x, z)) return true;
        var (u, v) = ToLocal(x, z);
        return PyramidShape.InPortico(this, u, v);
    }
}
