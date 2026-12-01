using System;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Dungeons;
using VoxelEngine.Content.Structures;
using VoxelEngine.Interaction;

namespace VoxelEngine.WorldGen.Structures.Dungeons;

/// <summary>
/// The cells of a buried dungeon (<see cref="DungeonSite"/>). <see cref="CellAt"/> is the one cell rule the chunk stamp
/// and any point query share, so every chunk the site crosses agrees: a tunnel's cells first (it cuts the room wall it
/// leaves through), then the shaft (the rope down its center from the entrance's anchor, the entrance's own cells, the
/// lining ringing the rope from the top ceiling to the ground), then the room layout's cell. GL-free and pure.
/// </summary>
public static class DungeonGenerator
{
    // A tunnel is framed every this many cells: posts at the sides and a beam across the roof
    private const int FrameSpacing = 4;

    /// <summary>The cell <paramref name="site"/> writes at world (x, y, z): <see cref="StructureCell.None"/> where it
    /// writes nothing, else a packed <see cref="StructureCell"/>.</summary>
    public static int CellAt(DungeonSite site, int x, int y, int z)
    {
        if (site.Spec.Access is AditAccess adit)
            foreach (var tunnel in site.Tunnels)
            {
                var cell = TunnelCell(adit, tunnel, x, y, z);
                if (cell != StructureCell.None) return cell;
            }

        if (site.Shaft is { } shaft)
        {
            var cell = ShaftCell(shaft, x, y, z, site.CeilingY);
            if (cell != StructureCell.None) return cell;
        }

        return site.Layout.CellAt(x - site.CenterX, y - site.FloorY, z - site.CenterZ);
    }

    /// <summary>A shaft's cell at world (x, y, z): the rope down its center from the entrance's anchor to
    /// <see cref="ShaftOpening.RopeBottomY"/>, else the entrance's own cell, else the lining ringing the rope over
    /// <paramref name="ceilingY"/> up to the ground; <see cref="StructureCell.None"/> elsewhere. Shared by a dungeon's
    /// shaft and an outpost's (<see cref="OutpostShafts"/>).</summary>
    internal static int ShaftCell(ShaftOpening shaft, int x, int y, int z, int ceilingY)
    {
        var access = shaft.Access;
        var dx = x - shaft.X;
        var dz = z - shaft.Z;
        if (dx == 0 && dz == 0 && y >= shaft.RopeBottomY && y < shaft.AnchorY) return StructureCell.Pack(access.Rope, 0);

        var entrance = access.Entrance;
        if (Math.Abs(dx) <= entrance.Half && Math.Abs(dz) <= entrance.Half && y >= shaft.EntranceY
            && y < shaft.EntranceY + entrance.Height)
        {
            var cell = entrance.CellAt(shaft.EntranceTurns, dx + entrance.Half, y - shaft.EntranceY, dz + entrance.Half);
            if (cell != StructureCell.None) return cell;
        }

        return Math.Abs(dx) <= 1 && Math.Abs(dz) <= 1 && y > ceilingY && y <= shaft.GroundY
            ? StructureCell.Pack(access.Wall, 0)
            : StructureCell.None;
    }

    // A tunnel: a three-high passage lined on every side, framed every few cells, a half step on each odd cell of a
    // climbing one, the room wall it leaves through cut open two high, and its mouth a door under a lintel (or, hidden,
    // plugged)
    private static int TunnelCell(AditAccess adit, AditTunnel tunnel, int x, int y, int z)
    {
        var (along, side) = tunnel.Local(x, z);
        if (along < 0 || along > tunnel.Length || Math.Abs(side) > 1) return StructureCell.None;
        var dy = y - tunnel.FloorAt(along);
        if (dy is < 0 or > 4) return StructureCell.None;
        if (along == 0) return side == 0 && dy is 1 or 2 ? StructureCell.Pack(BlockType.Air, 0) : StructureCell.None;

        var frame = along % FrameSpacing == 0;
        if (side != 0)
            return dy is >= 1 and <= 3 && frame
                ? StructureCell.Pack(adit.Beam, Placement.UprightHollow)
                : StructureCell.Pack(adit.Lining, 0);
        if (dy == 0) return StructureCell.Pack(adit.Lining, 0);
        if (dy == 4) return frame ? StructureCell.Pack(adit.Beam, AcrossFacing(tunnel)) : StructureCell.Pack(adit.Lining, 0);
        if (along == tunnel.Length) return MouthCell(adit, tunnel, dy);
        return dy == 1 && tunnel.Climbs && along % 2 == 1
            ? StructureCell.Pack(adit.Step, 0)
            : StructureCell.Pack(BlockType.Air, 0);
    }

    private static int MouthCell(AditAccess adit, AditTunnel tunnel, int dy)
    {
        if (dy == 3) return StructureCell.Pack(adit.Lining, 0);
        if (tunnel.Hidden) return StructureCell.Pack(adit.BackExit, 0);
        return StructureCell.Pack(dy == 1 ? adit.Door : adit.DoorUpper, OutwardFacing(tunnel));
    }

    // The facing state (north, south, west, east = 0..3) of a beam lying across the tunnel, and of a door whose panel faces
    // out of it
    private static byte AcrossFacing(AditTunnel tunnel) => tunnel.DirX != 0 ? (byte)0 : (byte)3;

    private static byte OutwardFacing(AditTunnel tunnel) =>
        tunnel.DirX > 0 ? (byte)3 : tunnel.DirX < 0 ? (byte)2 : tunnel.DirZ > 0 ? (byte)1 : (byte)0;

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
