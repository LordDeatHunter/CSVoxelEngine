using System;
using System.Collections.Generic;

namespace VoxelEngine.WorldGen.Garden.Puzzles;

/// <summary>
/// What a kind of puzzle is handed to look at a room and to furnish it (<see cref="IGardenPuzzle"/>): the room and the
/// garden round it, a stream of random numbers of its own, and the few things furnishing takes. Every method writes in the
/// garden's own frame.
/// </summary>
public sealed class GardenRoomSketch
{
    private readonly GardenSketch _garden;
    private readonly IReadOnlySet<int> _earlier;
    private readonly List<GardenCell[]> _pieces = [];
    private readonly List<GardenPanel> _panels = [];

    internal GardenRoomSketch(GardenSketch garden, GardenSpace room, ulong seed, IReadOnlySet<int> earlier)
    {
        _garden = garden;
        _earlier = earlier;
        Room = room;
        Nook = garden.Layout.NookOf(room.Index);
        Rng = new SplitMix64(seed);
    }

    public GardenSpace Room { get; }
    public GardenLayout Layout => _garden.Layout;

    /// <summary>The nook hidden behind one of the room's walls, or null.</summary>
    public GardenNook? Nook { get; }

    /// <summary>The room's own random numbers.</summary>
    public SplitMix64 Rng { get; }

    /// <summary>What solves the room, in the kind's own terms (<see cref="GardenPuzzleRoom.Answer"/>).</summary>
    public int[] Answer { get; set; } = [];

    /// <summary>The cell the room's small key floats over (<see cref="GardenPuzzleRoom.KeyOver"/>), or null.</summary>
    public GardenCell? KeyOver { get; set; }

    /// <summary>The pictures it wants found elsewhere on the floor, each a mural of its own.</summary>
    internal List<GardenGlyph[]> HintsWanted { get; } = [];

    /// <summary>A random number stream that every room of the floor with the same <paramref name="salt"/> shares: rooms of
    /// one kind that draw their answer from it ask for the same thing, so no mural is ever wrong for one of them.</summary>
    public SplitMix64 FloorRng(ulong salt) => new(SplitMix64.Mix(_garden.Site.Hash + salt * 31UL + (ulong)Room.Floor));

    /// <summary>The row of the room's floor a piece stands on.</summary>
    public int StandY => Room.FloorY + 1;

    /// <summary>Whether something may stand in the column: on the open floor, out of the doorways' lanes, and not in the
    /// middle, which stays free to walk over.</summary>
    public bool IsFree(int u, int v) =>
        Room.FreeArea.Holds(u, v) && !GardenDressing.IsDoorLane(Layout, Room, u, v, margin: 0)
        && !(u == Room.Box.CenterU && (v == Room.Box.CenterV || v == Room.Box.CenterV + 1))
        && !_garden.IsTaken(new GardenCell(u, StandY, v));

    /// <summary>Whether the space is sure to be reached before this room is solved (<see cref="GardenReach"/>).</summary>
    public bool IsReachedBefore(GardenSpace space) => GardenReach.IsBefore(Layout, space.Index, Room.Index, _earlier);

    /// <summary>Writes a block; its front, if it has one, looks along (<paramref name="du"/>, <paramref name="dv"/>).</summary>
    public void Put(GardenCell cell, ushort block, int du = 0, int dv = 1) => _garden.Put(cell, block, du, dv);

    /// <summary>Writes a block with its state byte as given (a fluid's level).</summary>
    public void PutState(GardenCell cell, ushort block, byte state) => _garden.PutState(cell, block, state);

    /// <summary>Keeps a cell open air.</summary>
    public void Clear(GardenCell cell) => _garden.Clear(cell);

    /// <summary>Whether the furniture wrote the cell already.</summary>
    public bool IsTaken(GardenCell cell) => _garden.IsTaken(cell);

    /// <summary>Counts the furniture of <paramref name="blocks"/> standing on the room's floor of the garden so far; false
    /// when one of them is not sure to be reached before this room is solved.</summary>
    public bool TryCountReached(ushort[] blocks, out int count)
    {
        count = 0;
        var sure = true;
        foreach (var cell in _garden.Standing(blocks, Room.FloorY))
        {
            count++;
            foreach (var space in Layout.SpaceArray)
                if (space.Holds(cell.U, cell.Y, cell.V)) sure &= IsReachedBefore(space);
        }
        return sure;
    }

    /// <summary>The columns a step in from the walls, where something may stand without being in anybody's way, of every
    /// place sure to be reached before this room is solved but the puzzle rooms: off the doorways' lanes, the murals and
    /// whatever else is furnished.</summary>
    public List<GardenCell> SpotsAlongWalls()
    {
        var spots = new List<GardenCell>();
        foreach (var space in Layout.SpaceArray)
        {
            if (space.Kind is not (GardenSpaceKind.Hub or GardenSpaceKind.Hall or GardenSpaceKind.Room)
                || space.Purpose == GardenRoomPurpose.Puzzle || !IsReachedBefore(space))
                continue;
            var ring = space.Box.Grown(-1);
            for (var u = ring.U0; u <= ring.U1; u++)
            for (var v = ring.V0; v <= ring.V1; v++)
            {
                if (u != ring.U0 && u != ring.U1 && v != ring.V0 && v != ring.V1) continue;
                var cell = new GardenCell(u, StandY, v);
                if (!GardenDressing.IsDoorLane(Layout, space, u, v, margin: 1) && !IsByFurniture(cell)) spots.Add(cell);
            }
        }
        return spots;
    }

    // Whether the cell or one beside it is furnished, a mural's clear cells included
    private bool IsByFurniture(GardenCell cell) =>
        IsTaken(cell) || IsTaken(cell with { U = cell.U - 1 }) || IsTaken(cell with { U = cell.U + 1 })
        || IsTaken(cell with { V = cell.V - 1 }) || IsTaken(cell with { V = cell.V + 1 });

    /// <summary>Names the cells of a piece players use or step on, and returns its number.</summary>
    public int AddPiece(params GardenCell[] cells)
    {
        _pieces.Add(cells);
        return _pieces.Count - 1;
    }

    /// <summary>Puts a picture on one of the room's own stones, on all four sides of the cell: a fixed one, or with a
    /// <paramref name="piece"/> what that piece shows.</summary>
    public void AddPanel(GardenCell cell, GardenGlyph[] glyphs, int piece = -1) =>
        _panels.Add(new GardenPanel { Cell = cell, Wall = null, Glyphs = glyphs, Piece = piece });

    /// <summary>Asks for a mural of <paramref name="glyphs"/> somewhere else on the floor, where it is sure to be found
    /// before the room is solved.</summary>
    public void WantHint(params GardenGlyph[] glyphs) => HintsWanted.Add(glyphs);

    /// <summary>Picks <paramref name="count"/> free columns apart from each other: with a column between them where the room
    /// has the space for it, side by side where not.</summary>
    public List<(int U, int V)> PickColumns(int count)
    {
        var free = new List<(int U, int V)>();
        var area = Room.FreeArea;
        for (var u = area.U0; u <= area.U1; u++)
        for (var v = area.V0; v <= area.V1; v++)
            if (IsFree(u, v)) free.Add((u, v));
        Shuffle(free, Rng);
        for (var gap = 2;; gap--)
        {
            var picked = new List<(int U, int V)>(count);
            foreach (var (u, v) in free)
            {
                if (picked.Count == count) break;
                if (picked.TrueForAll(p => Math.Max(Math.Abs(p.U - u), Math.Abs(p.V - v)) >= gap)) picked.Add((u, v));
            }
            if (picked.Count == count || gap == 1) return picked;
        }
    }

    /// <summary>Shuffles <paramref name="items"/> with <paramref name="rng"/>.</summary>
    public static void Shuffle<T>(IList<T> items, SplitMix64 rng)
    {
        for (var i = items.Count - 1; i > 0; i--)
        {
            var j = rng.NextInt(i + 1);
            (items[i], items[j]) = (items[j], items[i]);
        }
    }

    internal GardenPuzzleRoom Finish(IGardenPuzzle kind) => new()
    {
        Kind = kind, Room = Room, Pieces = _pieces, PieceBlocks = _pieces.ConvertAll(cells => _garden.BlockAt(cells[^1])),
        Answer = Answer, Panels = _panels, Nook = Nook, KeyOver = KeyOver,
    };
}
