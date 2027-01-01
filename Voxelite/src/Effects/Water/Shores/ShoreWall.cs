namespace VoxelEngine.Effects.Water.Shores;

/// <summary>
/// One block's width of wall a wave washes up: the column of fluid before it (<paramref name="X"/>, <paramref name="Z"/> from the
/// tile's corner), the way from there to the wall (<paramref name="WayX"/>, <paramref name="WayZ"/>), the row and number of the
/// surface, and whether the wall is a <see cref="ShoreGround.LowWall"/>. <paramref name="HasTop"/>: the top of that belongs to
/// this one of the up to four faces the wall has.
/// </summary>
public readonly record struct ShoreWall(int X, int Z, int WayX, int WayZ, int Level, byte Fluid, bool IsLow, bool HasTop);
