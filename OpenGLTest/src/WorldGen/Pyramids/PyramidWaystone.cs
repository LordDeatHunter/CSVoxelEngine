using System;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Structures;

namespace VoxelEngine.WorldGen.Pyramids;

/// <summary>
/// A pyramid's one waystone, GL-free and pure: it stands in the middle of the entry hall, straight down the entrance
/// tunnel from the doorway, on a low carved dais three wide with a brazier set flush into each of its corners (so nothing
/// hides the stone), between two colonnades that run along the tunnel (<see cref="IsColonnade"/>), so the walk goes round
/// it two wide on either side. Its facing is the way on into the dungeon, toward the doorway the main path leaves the
/// hall by, which a traveler arriving by it looks along (<see cref="Simulation.Waystones.WaystoneArrival"/>).
/// The dais is one row tall, or two where the stone on one row would have its halves in two chunks stacked one on the
/// other, so a stone is always written whole by one chunk (a world that kept an old chunk of the hall never gets half
/// a stone). Not a room of its own: the hall keeps its kind, doorways and dressing round it.
/// </summary>
internal static class PyramidWaystone
{
    // The dais's half-width round the stone's column, and the colonnades' distance across from it
    private const int DaisHalf = 1;
    private const int ColonnadeOffset = 4;

    /// <summary>The rows of the dais under the stone: one, or two when the stone on one row would straddle a chunk's
    /// bottom.</summary>
    internal static int DaisRows(PyramidSite s)
    {
        var lowerOnOneRow = s.Layout.EntryRoom.FloorY + 2;
        return Mod(lowerOnOneRow, Chunk.Size) == Chunk.Size - 1 ? 2 : 1;
    }

    /// <summary>The stone's lower cell in the pyramid's local frame: the entry hall's middle column, on the dais.</summary>
    internal static (int U, int Y, int V) LowerCell(PyramidSite s)
    {
        var entry = s.Layout.EntryRoom;
        return (entry.CenterU, entry.FloorY + DaisRows(s) + 1, entry.CenterV);
    }

    /// <summary>The engine facing both halves are written with: toward the doorway the main path leaves the entry hall by
    /// (<see cref="WayOn"/>).</summary>
    internal static byte Facing(PyramidSite s)
    {
        var (du, dv) = WayOn(s.Layout);
        var (dx, dz) = s.DirectionToWorld(du, dv);
        return PyramidPalette.FacingOf(dx, dz);
    }

    /// <summary>The local direction from the entry hall to the main path's next room, the way on into the dungeon (the
    /// two are grid neighbors on one level); the local +u should they not be.</summary>
    internal static (int DU, int DV) WayOn(PyramidLayout layout)
    {
        var entry = layout.EntryRoom;
        var next = layout.Rooms[layout.MainPath[1]];
        var du = Math.Sign(next.CenterU - entry.CenterU);
        var dv = Math.Sign(next.CenterV - entry.CenterV);
        return (du == 0) != (dv == 0) ? (du, dv) : (1, 0);
    }

    /// <summary>What the stone, its dais and the dais's braziers put at local (u, v), <paramref name="h"/> rows over the
    /// entry hall's floor, or <see cref="StructureCell.None"/> off them.</summary>
    internal static int CellAt(PyramidSite s, PyramidRoom entry, int u, int h, int v)
    {
        var du = u - entry.CenterU;
        var dv = v - entry.CenterV;
        if (Math.Abs(du) > DaisHalf || Math.Abs(dv) > DaisHalf) return StructureCell.None;
        var rows = DaisRows(s);
        var middle = du == 0 && dv == 0;
        if (h == 1 && Math.Abs(du) == DaisHalf && Math.Abs(dv) == DaisHalf) return StructureCell.Pack(PyramidPalette.Brazier, 0);
        if (h == 1 || (middle && h <= rows)) return PyramidPalette.Carved;
        if (middle && h == rows + 1) return StructureCell.Pack(PyramidPalette.Waystone, Facing(s));
        if (middle && h == rows + 2) return StructureCell.Pack(PyramidPalette.WaystoneUpper, Facing(s));
        return StructureCell.None;
    }

    /// <summary>Whether local (u, v) holds one of the entry hall's pillars: two colonnades along the tunnel, one each side
    /// of the dais with a lane two wide between, and clear of every doorway lane.</summary>
    internal static bool IsColonnade(PyramidRoom entry, int u, int v)
    {
        var du = Math.Abs(u - entry.CenterU);
        var dv = Math.Abs(v - entry.CenterV);
        return dv == ColonnadeOffset && du is 2 or 4;
    }

    private static int Mod(int value, int by) => ((value % by) + by) % by;
}
