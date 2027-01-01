namespace VoxelEngine.WorldGen.Structures.Dungeons;

/// <summary>
/// One tunnel of an adit-reached dungeon: it leaves its room through wall cell (<see cref="WallX"/>, <see cref="WallZ"/>)
/// heading (<see cref="DirX"/>, <see cref="DirZ"/>), floored at <see cref="FloorY"/> there and, when it
/// <see cref="Climbs"/>, one row higher every two cells (<see cref="FloorAt"/>), and runs <see cref="Length"/> cells past
/// the wall to its mouth, beyond which the ground has fallen to its floor. Its passage reaches <see cref="HalfWidth"/> cells
/// either side of its axis and <see cref="Height"/> rows over its floor, its side walls one column beyond and its roof one
/// row over. Immutable.
/// </summary>
public sealed record AditTunnel(int WallX, int WallZ, int DirX, int DirZ, int FloorY, int Length, bool Climbs, int HalfWidth,
    int Height)
{
    /// <summary>The floor row <paramref name="along"/> cells past the wall: an odd cell of a climbing tunnel holds a half step
    /// on top of it, halfway to the next row.</summary>
    public int FloorAt(int along) => Climbs ? FloorY + along / 2 : FloorY;

    /// <summary>The tunnel's top row: the roof over its mouth.</summary>
    public int TopY => FloorAt(Length) + Height + 1;

    /// <summary>The tunnel's bounds: its cells and the side walls, inclusive.</summary>
    public int MinX => System.Math.Min(WallX, WallX + DirX * Length) - (DirX == 0 ? HalfWidth + 1 : 0);

    /// <inheritdoc cref="MinX"/>
    public int MaxX => System.Math.Max(WallX, WallX + DirX * Length) + (DirX == 0 ? HalfWidth + 1 : 0);

    /// <inheritdoc cref="MinX"/>
    public int MinZ => System.Math.Min(WallZ, WallZ + DirZ * Length) - (DirZ == 0 ? HalfWidth + 1 : 0);

    /// <inheritdoc cref="MinX"/>
    public int MaxZ => System.Math.Max(WallZ, WallZ + DirZ * Length) + (DirZ == 0 ? HalfWidth + 1 : 0);

    /// <summary>How far world column (x, z) lies along the tunnel from its wall cell and how far beside its axis.</summary>
    public (int Along, int Side) Local(int x, int z) =>
        DirX != 0 ? ((x - WallX) * DirX, z - WallZ) : ((z - WallZ) * DirZ, x - WallX);
}
