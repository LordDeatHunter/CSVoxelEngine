using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen.Structures;

namespace VoxelEngine.WorldGen.Pyramids;

/// <summary>
/// A pyramid's cells, GL-free and pure: one cell function (<see cref="CellAt"/>) that the chunk stamp
/// (<see cref="StampSite"/>) and every point query share, so the two agree across chunk seams. In order: the spiral
/// stairs, the passages between rooms (doorways, the hidden niche's false wall, the treasury's seal), the rooms with
/// everything in and round them (<see cref="PyramidRoomCells"/>), the entrance tunnel and its carved frame, the crypt's
/// brick shell, and the stepped mass itself (bricks, the step tops tiled); out in front, the portico. Off all of it the
/// pyramid writes nothing (<see cref="StructureCell.None"/>): the terrain under the footprint, the dunes over its sides.
/// </summary>
internal static class PyramidCells
{
    // The entrance tunnel's half-width and its air rows over the base
    private const int TunnelHalfWidth = 1;
    private const int TunnelRows = 4;
    // The crypt's brick shell round its rooms
    private const int CryptShell = 2;

    /// <summary>The cell <paramref name="s"/> writes at world (x, y, z): a packed <see cref="StructureCell"/>, or
    /// <see cref="StructureCell.None"/>.</summary>
    internal static int CellAt(PyramidSite s, int x, int y, int z)
    {
        var (u, v) = s.ToLocal(x, z);
        return CellAtLocal(s, u, y, v);
    }

    internal static int CellAtLocal(PyramidSite s, int u, int y, int v) =>
        CellAtLocal(s, s.Layout.LinkArray, s.Layout.RoomArray, u, y, v);

    // The cell function over a subset of the links and rooms: the chunk stamp passes only those whose footprint meets
    // the chunk, which answers the same for every column inside it
    private static int CellAtLocal(PyramidSite s, ReadOnlySpan<PyramidLink> links, ReadOnlySpan<PyramidRoom> rooms,
        int u, int y, int v)
    {
        if (y < s.BottomY || y > s.WriteTopY) return StructureCell.None;

        foreach (var link in links)
        {
            var cell = LinkCell(s, link, u, y, v);
            if (cell != StructureCell.None) return cell;
        }

        var tunnel = TunnelAir(s, u, y, v);
        if (tunnel != StructureCell.None) return tunnel;

        foreach (var room in rooms)
        {
            if (u < room.U0 - PyramidRoomCells.SideReach || u > room.U1 + PyramidRoomCells.SideReach
                || v < room.V0 - PyramidRoomCells.SideReach || v > room.V1 + PyramidRoomCells.SideReach
                || y < room.FloorY - PyramidRoomCells.BelowReach || y > room.CeilingY + PyramidRoomCells.AboveReach)
                continue;
            var cell = PyramidRoomCells.CellAt(s, room, u, y, v);
            if (cell != StructureCell.None) return cell;
        }

        var frame = TunnelFrame(s, u, y, v);
        if (frame != StructureCell.None) return frame;

        if (y < s.BaseY) return CryptShellCell(s, u, y, v);
        if (PyramidShape.InMass(s, u, y, v))
            return y == PyramidShape.MassTop(s, u, v) ? PyramidPalette.Tiles : PyramidPalette.Bricks;
        return PorticoCell(s, u, y, v);
    }

    // A stair's ring and pillar, or a passage between two rooms on one level
    private static int LinkCell(PyramidSite s, PyramidLink link, int u, int y, int v)
    {
        var rooms = s.Layout.Rooms;
        var a = rooms[link.A];
        var b = rooms[link.B];
        if (link.Kind == PyramidLinkKind.Stair) return PyramidStair.CellAt(a, b, u, y, v);

        var du = Math.Sign(b.CenterU - a.CenterU);
        var dv = Math.Sign(b.CenterV - a.CenterV);
        int along, across, from, to;
        if (du != 0)
        {
            along = u;
            across = v - a.CenterV;
            from = du > 0 ? a.U1 + 1 : b.U1 + 1;
            to = du > 0 ? b.U0 - 1 : a.U0 - 1;
        }
        else
        {
            along = v;
            across = u - a.CenterU;
            from = dv > 0 ? a.V1 + 1 : b.V1 + 1;
            to = dv > 0 ? b.V0 - 1 : a.V0 - 1;
        }
        if (along < from || along > to) return StructureCell.None;
        var h = y - a.FloorY;

        if (link.Kind == PyramidLinkKind.Hidden)
        {
            if (across != 0 || h < 0 || h > 2) return StructureCell.None;
            if (h == 0) return PyramidPalette.Tiles;
            // The false wall fills the mouth in the wall of the room it hides from (the niche's parent)
            var parent = a.Kind == PyramidRoomKind.TreasureNiche ? b : a;
            var fromRoom = du > 0 || dv > 0 ? a : b;
            var mouth = parent == fromRoom ? from : to;
            return along == mouth ? PyramidPalette.HiddenWall : BlockType.Air;
        }

        if (Math.Abs(across) > TunnelHalfWidth || h < 0 || h > 3) return StructureCell.None;
        if (h == 0) return PyramidPalette.Tiles;
        if (link.Kind is PyramidLinkKind.Sealed or PyramidLinkKind.Plugged)
        {
            // The mouth in the first room's wall (the crypt's for the seal, the host's for a plug)
            var mouth = du > 0 || dv > 0 ? from : to;
            if (along == mouth)
                return link.Kind == PyramidLinkKind.Sealed ? PyramidPalette.Seal : PyramidPalette.PlugBricks;
        }
        return BlockType.Air;
    }

    // The entrance tunnel from the face to the entry hall: its air and floor, before any room's wall
    private static int TunnelAir(PyramidSite s, int u, int y, int v)
    {
        if (u < -s.HalfWidth || u >= s.Layout.EntryRoom.U0 || Math.Abs(v) > TunnelHalfWidth) return StructureCell.None;
        var h = y - s.BaseY;
        if (h < 0 || h > TunnelRows) return StructureCell.None;
        return h == 0 ? PyramidPalette.Tiles : BlockType.Air;
    }

    // The tunnel's carved frame on the face's first two rows of depth, and braziers along its walls
    private static int TunnelFrame(PyramidSite s, int u, int y, int v)
    {
        var entry = s.Layout.EntryRoom;
        if (u < -s.HalfWidth || u >= entry.U0 - 1) return StructureCell.None;
        var h = y - s.BaseY;
        if (h < 1 || h > TunnelRows + 3) return StructureCell.None;
        if (u <= -s.HalfWidth + 1 && Math.Abs(v) <= TunnelHalfWidth + 2) return PyramidPalette.Carved;
        if (Math.Abs(v) == TunnelHalfWidth + 1 && h == 3 && (entry.U0 - u) % 6 == 3) return PyramidPalette.Brazier;
        return StructureCell.None;
    }

    // Under the base: only the crypt's shell (its rooms, passages and the long stair answered before this)
    private static int CryptShellCell(PyramidSite s, int u, int y, int v)
    {
        foreach (var room in s.Layout.RoomArray)
        {
            if (room.Level >= 0) continue;
            if (u >= room.U0 - CryptShell && u <= room.U1 + CryptShell && v >= room.V0 - CryptShell
                && v <= room.V1 + CryptShell && y >= room.FloorY - 1 && y <= room.CeilingY + 1)
                return PyramidPalette.Bricks;
        }
        // The long stair's shaft wall through the ground between the crypt and the base
        var ante = s.Layout.Antechamber;
        if (Math.Max(Math.Abs(u - ante.CenterU), Math.Abs(v - ante.CenterV)) <= PyramidStair.Radius + 1
            && y > ante.CeilingY)
            return PyramidPalette.Bricks;
        // The passages between the crypt's rooms run through their shells
        if (y >= ante.FloorY - 1 && y <= ante.FloorY + 4 && Math.Abs(v) <= 2 && u > ante.U1 && u < s.Layout.Treasury.U1)
            return PyramidPalette.Bricks;
        return StructureCell.None;
    }

    // In front of the entrance face: the porch floor, the colonnade under the lintel, the lintel
    private static int PorticoCell(PyramidSite s, int u, int y, int v)
    {
        if (!PyramidShape.InPortico(s, u, v)) return StructureCell.None;
        var h = y - s.BaseY;
        if (h == 0) return PyramidPalette.Tiles;
        if (h < 0) return StructureCell.None;
        var lintel = PyramidShape.UnderLintel(s, u, v);
        if (h == PyramidShape.LintelRise && lintel) return PyramidPalette.Carved;
        if (h > 0 && h < PyramidShape.LintelRise && PyramidShape.IsPillar(s, u, v)) return PyramidPalette.Pillar;
        if (h > 0 && h <= PyramidShape.LintelRise) return BlockType.Air;
        return StructureCell.None;
    }

    /// <summary>
    /// Writes <paramref name="s"/>'s cells inside the chunk whose minimum corner is (<paramref name="worldX0"/>,
    /// <paramref name="worldY0"/>, <paramref name="worldZ0"/>), then clears whatever the surface scatter set on its exposed
    /// steps (a cactus, a shrub; never the dune sand drifted over them). Every written cell's state byte is assigned.
    /// </summary>
    internal static void StampSite(ushort[] blocks, ref byte[]? state, int worldX0, int worldY0, int worldZ0, PyramidSite s)
    {
        var yLo = Math.Max(s.BottomY, worldY0);
        var yHi = Math.Min(s.WriteTopY, worldY0 + Chunk.Size - 1);
        if (yLo > yHi) return;
        var (u0, v0, u1, v1) = LocalBounds(s, worldX0, worldZ0);
        var links = NearLinks(s, u0, v0, u1, v1, yLo, yHi);
        var rooms = NearRooms(s, u0, v0, u1, v1, yLo, yHi);
        for (var lz = 0; lz < Chunk.Size; lz++)
        for (var lx = 0; lx < Chunk.Size; lx++)
        {
            var x = worldX0 + lx;
            var z = worldZ0 + lz;
            var (u, v) = s.ToLocal(x, z);
            var onBase = Math.Max(Math.Abs(u), Math.Abs(v)) <= s.HalfWidth;
            if (!onBase && !PyramidShape.InPortico(s, u, v)) continue;
            var massTop = onBase ? PyramidShape.MassTop(s, u, v) : int.MinValue;
            for (var y = yLo; y <= yHi; y++)
            {
                var index = Chunk.Idx(lx, y - worldY0, lz);
                var cell = CellAtLocal(s, links, rooms, u, y, v);
                if (cell >= 0)
                {
                    StructureStamper.WriteCell(blocks, ref state, index, cell);
                    continue;
                }
                // The scatter over an exposed step: anything that is not a whole block of ground goes
                if (onBase && y > massTop && y <= massTop + PyramidConfig.ClearRowsAbove && blocks[index] != BlockType.Air
                    && !BlockType.HoldsFullFace(blocks[index], 0))
                    StructureStamper.WriteCell(blocks, ref state, index, BlockType.Air, 0);
            }
        }
    }

    // The chunk's columns in the site's frame: the box round its four corners
    private static (int U0, int V0, int U1, int V1) LocalBounds(PyramidSite s, int worldX0, int worldZ0)
    {
        int u0 = int.MaxValue, v0 = int.MaxValue, u1 = int.MinValue, v1 = int.MinValue;
        for (var corner = 0; corner < 4; corner++)
        {
            var (u, v) = s.ToLocal(worldX0 + (corner & 1) * (Chunk.Size - 1), worldZ0 + (corner >> 1) * (Chunk.Size - 1));
            u0 = Math.Min(u0, u);
            v0 = Math.Min(v0, v);
            u1 = Math.Max(u1, u);
            v1 = Math.Max(v1, v);
        }
        return (u0, v0, u1, v1);
    }

    // The links that can write inside the box: a passage lies between its two rooms, a stair round its lower room's
    // center, so the two rooms' boxes grown by the stair's reach hold either
    private static PyramidLink[] NearLinks(PyramidSite s, int u0, int v0, int u1, int v1, int yLo, int yHi)
    {
        var rooms = s.Layout.RoomArray;
        var reach = PyramidStair.Radius + 1;
        var near = new List<PyramidLink>();
        foreach (var link in s.Layout.LinkArray)
        {
            var a = rooms[link.A];
            var b = rooms[link.B];
            if (Math.Min(a.U0, b.U0) - reach > u1 || Math.Max(a.U1, b.U1) + reach < u0) continue;
            if (Math.Min(a.V0, b.V0) - reach > v1 || Math.Max(a.V1, b.V1) + reach < v0) continue;
            if (Math.Min(a.FloorY, b.FloorY) > yHi || Math.Max(a.CeilingY, b.CeilingY) < yLo) continue;
            near.Add(link);
        }
        return near.ToArray();
    }

    // The rooms whose cells (walls, dressing and all) can fall inside the box
    private static PyramidRoom[] NearRooms(PyramidSite s, int u0, int v0, int u1, int v1, int yLo, int yHi)
    {
        var near = new List<PyramidRoom>();
        foreach (var room in s.Layout.RoomArray)
        {
            if (room.U0 - PyramidRoomCells.SideReach > u1 || room.U1 + PyramidRoomCells.SideReach < u0) continue;
            if (room.V0 - PyramidRoomCells.SideReach > v1 || room.V1 + PyramidRoomCells.SideReach < v0) continue;
            if (room.FloorY - PyramidRoomCells.BelowReach > yHi || room.CeilingY + PyramidRoomCells.AboveReach < yLo) continue;
            near.Add(room);
        }
        return near.ToArray();
    }
}
