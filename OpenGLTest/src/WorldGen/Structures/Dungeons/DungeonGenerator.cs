using System;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Structures;

namespace VoxelEngine.WorldGen.Structures.Dungeons;

/// <summary>
/// The cells of a buried dungeon (<see cref="DungeonSite"/>). <see cref="CellAt"/> is the one cell rule the chunk stamp
/// and any point query share, so every chunk the site crosses agrees: the shaft's center column holds the rope from the
/// entrance's anchor down to <see cref="DungeonSite.RopeBottomY"/>; otherwise the entrance's own cell wins where it writes
/// one; under it the shaft's lining rings the rope from the top ceiling up to the ground; and below that the room layout's
/// cell. GL-free and pure.
/// </summary>
public static class DungeonGenerator
{
    /// <summary>The cell <paramref name="site"/> writes at world (x, y, z): <see cref="StructureCell.None"/> where it
    /// writes nothing, else a packed <see cref="StructureCell"/>.</summary>
    public static int CellAt(DungeonSite site, int x, int y, int z)
    {
        var spec = site.Spec;
        var dx = x - site.ShaftX;
        var dz = z - site.ShaftZ;
        if (dx == 0 && dz == 0 && y >= site.RopeBottomY && y < site.AnchorY)
            return StructureCell.Pack(spec.ShaftRope, 0);

        var entrance = spec.Entrance;
        if (Math.Abs(dx) <= entrance.Half && Math.Abs(dz) <= entrance.Half && y >= site.EntranceY
            && y < site.EntranceY + entrance.Height)
        {
            var cell = entrance.CellAt(site.EntranceTurns, dx + entrance.Half, y - site.EntranceY, dz + entrance.Half);
            if (cell != StructureCell.None) return cell;
        }

        if (Math.Abs(dx) <= 1 && Math.Abs(dz) <= 1 && y > site.CeilingY && y <= site.GroundY)
            return StructureCell.Pack(spec.ShaftWall, 0);

        return site.Layout.CellAt(x - site.CenterX, y - site.FloorY, z - site.CenterZ);
    }

    /// <summary>Writes the part of <paramref name="site"/> inside the chunk whose minimum corner is (worldX0, worldY0,
    /// worldZ0), assigning each written cell's state (the block id decides what it means).</summary>
    public static void StampSite(DungeonSite site, ushort[] blocks, ref byte[]? state, int worldX0, int worldY0, int worldZ0)
    {
        var xHi = Math.Min(site.MaxX, worldX0 + Chunk.Size - 1);
        var zHi = Math.Min(site.MaxZ, worldZ0 + Chunk.Size - 1);
        var yHi = Math.Min(site.TopY, worldY0 + Chunk.Size - 1);
        for (var x = Math.Max(site.MinX, worldX0); x <= xHi; x++)
        for (var z = Math.Max(site.MinZ, worldZ0); z <= zHi; z++)
        for (var y = Math.Max(site.BottomY, worldY0); y <= yHi; y++)
        {
            var cell = CellAt(site, x, y, z);
            if (cell >= 0) StructureStamper.WriteCell(blocks, ref state, Chunk.Idx(x - worldX0, y - worldY0, z - worldZ0), cell);
        }
    }
}
