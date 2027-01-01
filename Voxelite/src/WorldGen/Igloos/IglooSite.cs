namespace VoxelEngine.WorldGen.Igloos;

/// <summary>
/// One igloo, as its cell's hash and its ground decided it (<see cref="IglooSites"/>): where its hall stands and how
/// big it is, which way its crawl tunnel leaves, whether it has side domes or a cellar, and whether a yeti lives in it.
/// <see cref="Blueprint"/> holds every cell it writes, so each chunk it crosses stamps its own part of the same igloo.
/// </summary>
/// <param name="CellX">Its igloo cell.</param>
/// <param name="CellZ">Its igloo cell.</param>
/// <param name="CenterX">The hall's center column, where the fire pit is.</param>
/// <param name="CenterZ">The hall's center column.</param>
/// <param name="Ground">The world y of the hall's floor bricks; the hall's air starts one above.</param>
/// <param name="Radius">The hall's radius.</param>
/// <param name="Entrance">The way the tunnel leaves the hall, as a horizontal facing (north -Z 0, south +Z 1, west -X 2,
/// east +X 3).</param>
/// <param name="TunnelLength">How far the tunnel runs past the hall's wall.</param>
/// <param name="SideDomes">Bit 0: a side dome on the tunnel's left; bit 1: one on its right.</param>
/// <param name="Cellar">Whether a cellar lies under the back of the hall.</param>
/// <param name="LivedIn">Whether a yeti lives in it and guards a hoard; an abandoned one is holed and drifted.</param>
/// <param name="Hash">The cell's hash, which the dressing draws its rolls from.</param>
public sealed record IglooSite(int CellX, int CellZ, int CenterX, int CenterZ, int Ground, int Radius, int Entrance,
    int TunnelLength, int SideDomes, bool Cellar, bool LivedIn, ulong Hash)
{
    private IglooBlueprint? _blueprint;

    /// <summary>The cells the igloo writes; built once, a pure function of the site.</summary>
    internal IglooBlueprint Blueprint => _blueprint ??= IglooBlueprint.Build(this);

    /// <summary>How far under the floor the igloo writes.</summary>
    public int Depth => Cellar ? IglooConfig.CellarDepth : IglooConfig.FoundationDepth;

    /// <summary>The lowest world y the igloo writes.</summary>
    public int BottomY => Ground - Depth;

    /// <summary>The highest world y the igloo writes: the top of the hall's dome.</summary>
    public int TopY => Ground + Radius;

    /// <summary>The unit step of the tunnel's direction on x and z.</summary>
    public (int X, int Z) Out => DirectionOf(Entrance);

    /// <summary>The unit step to the tunnel's left on x and z.</summary>
    public (int X, int Z) Left => (Out.Z, -Out.X);

    /// <summary>The cell a player stands in just outside the tunnel's mouth.</summary>
    public (int X, int Y, int Z) Doorstep
    {
        get
        {
            var far = Radius + TunnelLength + 1;
            return (CenterX + Out.X * far, Ground + 1, CenterZ + Out.Z * far);
        }
    }

    /// <summary>The x and z step of a horizontal facing.</summary>
    public static (int X, int Z) DirectionOf(int facing) => facing switch
    {
        0 => (0, -1),
        1 => (0, 1),
        2 => (-1, 0),
        _ => (1, 0),
    };
}
