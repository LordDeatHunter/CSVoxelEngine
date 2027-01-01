namespace VoxelEngine.WorldGen.Outposts;

/// <summary>
/// One mine gallery of an outpost: a straight corridor three wide and <see cref="OutpostConfig.GalleryHeight"/> high leaving the hall's center along
/// (<see cref="DirX"/>, <see cref="DirZ"/>) at floor level, from step <see cref="Start"/> to <see cref="End"/>. What
/// the terrain it crosses asks of it is its <see cref="OutpostBridge"/>.
/// </summary>
/// <param name="DirX">The gallery's heading, one of the four axis steps.</param>
/// <param name="DirZ">See <paramref name="DirX"/>.</param>
/// <param name="Start">The first step the gallery owns, still inside the hall.</param>
/// <param name="End">Its last step.</param>
/// <param name="RopeSide">The side its first bridge may hang a rope off: -1 left, 1 right, 0 for none.</param>
/// <param name="Chest">Whether it holds a chest at its face when it ends in rock.</param>
public readonly record struct OutpostGallery(int DirX, int DirZ, int Start, int End, int RopeSide, bool Chest)
{
    /// <summary>The world column of lane <paramref name="side"/> (-2..2, left to right) at step <paramref name="t"/>
    /// of a gallery leaving (<paramref name="centerX"/>, <paramref name="centerZ"/>).</summary>
    public (int X, int Z) Column(int centerX, int centerZ, int t, int side) =>
        (centerX + DirX * t - DirZ * side, centerZ + DirZ * t + DirX * side);
}
