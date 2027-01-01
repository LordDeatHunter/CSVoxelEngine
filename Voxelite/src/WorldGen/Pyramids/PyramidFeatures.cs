using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.Structures;

namespace VoxelEngine.WorldGen.Pyramids;

/// <summary>
/// The places in a pyramid its living side needs, worked out once per site from its layout and cells (pure, GL-free):
/// every sarcophagus with a mummy in it (where it stands up and which way it faces, in a fixed order whose index is its
/// save id), the throne the pharaoh sits on, the treasury's seal cells, the waystone, and which room holds a cell. Built lazily by
/// <see cref="PyramidSite.Features"/>.
/// </summary>
public sealed class PyramidFeatures
{
    internal PyramidFeatures(PyramidSite site)
    {
        Site = site;
        var layout = site.Layout;
        foreach (var room in layout.Rooms)
        {
            AddSarcophagi(site, room);
            if (room.Kind != PyramidRoomKind.FalseBurial) continue;
            var (a, b, h) = PyramidRoomCells.DaisSarcophagus(room);
            AddCoffin(site, room, a, b, h);
        }

        var chamber = layout.Chamber;
        var (ta, tb, th) = PyramidRoomCells.ThroneSeat(chamber);
        // The seat's middle, eased off the throne's back so a body wider than its cell does not start inside it
        var (fx, fz) = DirectionOf(chamber, -1, 0);
        ThroneFeet = FeetAt(site, chamber, ta, tb, th) + new Vector3(fx, 0f, fz) * ThroneClearance;
        ThroneFacing = YawAlong(site, chamber, -1, 0);

        var (wu, wy, wv) = PyramidWaystone.LowerCell(site);
        var (wx, wz) = site.ToWorld(wu, wv);
        Waystone = (wx, wy, wz);

        var treasury = layout.Treasury;
        var u0 = Math.Min(chamber.U1, treasury.U0);
        var u1 = Math.Max(chamber.U0, treasury.U1);
        var v0 = Math.Min(chamber.V0, treasury.V0);
        var v1 = Math.Max(chamber.V1, treasury.V1);
        for (var u = u0; u <= u1; u++)
        for (var v = v0; v <= v1; v++)
        for (var y = chamber.FloorY; y <= chamber.FloorY + 4; y++)
        {
            var cell = PyramidCells.CellAtLocal(site, u, y, v);
            if (cell < 0 || StructureCell.BlockOf(cell) != PyramidPalette.Seal) continue;
            var (x, z) = site.ToWorld(u, v);
            _seal.Add((x, y, z));
        }
    }

    private readonly List<PyramidSarcophagus> _sarcophagi = [];
    private readonly List<(int X, int Y, int Z)> _seal = [];
    private readonly List<PyramidCoffin> _coffins = [];

    public PyramidSite Site { get; }

    /// <summary>Every sarcophagus that holds a mummy, in a fixed order: its index is the one a save keeps.</summary>
    public IReadOnlyList<PyramidSarcophagus> Sarcophagi => _sarcophagi;

    /// <summary>Every sarcophagus the pyramid holds, the false burial chamber's empty one included.</summary>
    public IReadOnlyList<PyramidCoffin> Coffins => _coffins;

    /// <summary>The cells of the treasury's seal.</summary>
    public IReadOnlyList<(int X, int Y, int Z)> SealCells => _seal;

    /// <summary>Where the pharaoh's feet rest on its throne's dais, and the yaw it faces (down the hall).</summary>
    public Vector3 ThroneFeet { get; }
    public float ThroneFacing { get; }

    /// <summary>The lower cell of the pyramid's one waystone, in the middle of its entry hall (<see cref="PyramidWaystone"/>).</summary>
    public (int X, int Y, int Z) Waystone { get; }

    /// <summary>The room whose interior or floor holds the world cell (x, y, z), or null.</summary>
    public PyramidRoom? RoomAt(int x, int y, int z)
    {
        var (u, v) = Site.ToLocal(x, z);
        foreach (var room in Site.Layout.Rooms)
            if (room.Covers(u, v) && y >= room.FloorY && y <= room.FloorY + room.Height)
                return room;
        return null;
    }

    /// <summary>The world cell of a room's own (a, b) at <paramref name="h"/> rows over its floor.</summary>
    public (int X, int Y, int Z) CellOf(PyramidRoom room, int a, int b, int h)
    {
        var (u, v) = room.FromRoom(a, b);
        var (x, z) = Site.ToWorld(u, v);
        return (x, room.FloorY + h, z);
    }

    /// <summary>The world direction of a room's own (da, db).</summary>
    public (int X, int Z) DirectionOf(PyramidRoom room, int da, int db)
    {
        var (u0, v0) = room.FromRoom(0, 0);
        var (u1, v1) = room.FromRoom(da, db);
        return Site.DirectionToWorld(u1 - u0, v1 - v0);
    }

    // A mummy lies in each pair whose head cell stands (a doorway lane may have taken it): it stands up on the floor past
    // the pair's end toward the room's middle, facing away from it, so it rises lying back along the lid
    private void AddSarcophagi(PyramidSite site, PyramidRoom room)
    {
        foreach (var (head, side) in PyramidRoomCells.SarcophagusPairs(room))
        {
            var b = side < 0 ? 0 : room.Width - 1;
            var (hu, hv) = room.FromRoom(head, b);
            var cell = PyramidCells.CellAtLocal(site, hu, room.FloorY + 1, hv);
            if (cell < 0 || StructureCell.BlockOf(cell) != PyramidPalette.Sarcophagus) continue;
            AddCoffin(site, room, head, b, 1);
            var standA = PyramidRoomCells.SarcophagusStandA(room, head);
            _sarcophagi.Add(new PyramidSarcophagus(room.Index, FeetAt(site, room, standA, b, 1),
                YawAlong(site, room, standA > head ? 1 : -1, 0), room.Kind == PyramidRoomKind.BurialChamber));
        }
    }

    // The sarcophagus whose head half the room holds at its own (a, b, h): its foot half lies one further along a
    private void AddCoffin(PyramidSite site, PyramidRoom room, int a, int b, int h)
    {
        var (u, v) = room.FromRoom(a, b);
        var cell = PyramidCells.CellAtLocal(site, u, room.FloorY + h, v);
        if (cell < 0 || StructureCell.BlockOf(cell) != PyramidPalette.Sarcophagus) return;
        _coffins.Add(new PyramidCoffin(CellOf(room, a, b, h), CellOf(room, a + 1, b, h), StructureCell.StateOf(cell)));
    }

    // How far the pharaoh's feet sit forward of the seat's middle: its half-width past half a cell, and a little more
    private const float ThroneClearance = 0.12f;

    private static Vector3 FeetAt(PyramidSite site, PyramidRoom room, int a, int b, int h)
    {
        var (u, v) = room.FromRoom(a, b);
        var (x, z) = site.ToWorld(u, v);
        return new Vector3(x + 0.5f, room.FloorY + h, z + 0.5f);
    }

    // The yaw a body faces looking along the room's own (da, db), as a mob's facing reads it
    private static float YawAlong(PyramidSite site, PyramidRoom room, int da, int db)
    {
        var (u0, v0) = room.FromRoom(0, 0);
        var (u1, v1) = room.FromRoom(da, db);
        var (dx, dz) = site.DirectionToWorld(u1 - u0, v1 - v0);
        return MathF.Atan2(-dx, -dz);
    }
}
