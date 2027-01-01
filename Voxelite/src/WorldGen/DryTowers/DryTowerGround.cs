using System;

namespace VoxelEngine.WorldGen.DryTowers;

/// <summary>
/// Which square tiles of a group's box (<see cref="DryTowerConfig.ClearTile"/>) belong to another landform: an oasis, a salt
/// flat, a butte. The scree slope is the wide, low part of a group and gives way to them (<see cref="Room"/>), so a group
/// finds a place in land full of small features and moves none of them. Immutable.
/// </summary>
internal sealed class DryTowerGround(int minX, int minZ, bool[,] taken)
{
    private const int Tile = DryTowerConfig.ClearTile;
    // Past this many tiles a slope of the steepest bank is higher than any scree
    private const int Rings = 7;

    /// <summary>The room of a column with no other landform near it.</summary>
    internal const float FullRoom = Rings * Tile;

    /// <summary>The blocks between (x, z) and the nearest taken tile, 0 inside one, at most <see cref="FullRoom"/>.</summary>
    internal float Room(float x, float z)
    {
        var (dx, dz) = (x - minX, z - minZ);
        var tx = (int)MathF.Floor(dx / Tile);
        var tz = (int)MathF.Floor(dz / Tile);
        var least = FullRoom * FullRoom;
        for (var i = Math.Max(0, tx - Rings); i <= Math.Min(taken.GetLength(0) - 1, tx + Rings); i++)
        for (var j = Math.Max(0, tz - Rings); j <= Math.Min(taken.GetLength(1) - 1, tz + Rings); j++)
        {
            if (!taken[i, j]) continue;
            var ox = MathF.Max(0f, MathF.Max(i * Tile - dx, dx - (i + 1) * Tile));
            var oz = MathF.Max(0f, MathF.Max(j * Tile - dz, dz - (j + 1) * Tile));
            least = MathF.Min(least, ox * ox + oz * oz);
        }
        return MathF.Sqrt(least);
    }
}
