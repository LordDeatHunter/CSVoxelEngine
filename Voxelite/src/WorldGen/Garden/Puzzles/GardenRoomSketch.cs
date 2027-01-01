using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen.Garden.Statues;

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
    private readonly ulong _seed;
    private readonly List<GardenCell[]> _pieces = [];
    private readonly List<GardenPanel> _panels = [];

    internal GardenRoomSketch(GardenSketch garden, GardenSpace room, ulong seed, IReadOnlySet<int> earlier)
    {
        _garden = garden;
        _earlier = earlier;
        _seed = seed;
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

    /// <summary>The nooks any of which solves the room (<see cref="GardenPuzzleRoom.Nooks"/>).</summary>
    internal GardenNook[] Nooks { get; private set; } = [];

    /// <summary>The cell the room's small key floats over (<see cref="GardenPuzzleRoom.KeyOver"/>), or null.</summary>
    public GardenCell? KeyOver { get; set; }

    /// <summary>The pictures it wants found elsewhere on the floor, each a mural of its own.</summary>
    internal List<GardenPicture> HintsWanted { get; } = [];

    /// <summary>The quarter turns from the garden's frame to the world's: a local side (<see cref="GardenLink.Side"/>) plus
    /// these is the world's, 0 +x, 1 +z, 2 -x, 3 -z.</summary>
    public int Turns => (_garden.Site.Facing + 1) & 3;

    /// <summary>A number of the room's own that is the same whenever it is asked for: what
    /// <see cref="IGardenPuzzle.Fits"/> and <see cref="IGardenPuzzle.Furnish"/> both lay a room out from, so that the one
    /// answers for the other.</summary>
    public ulong HashOf(ulong salt) => SplitMix64.Mix(_seed ^ SplitMix64.Mix(salt));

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

    /// <summary>Writes a block after everything else of the garden (<see cref="GardenSketch.PutLast"/>).</summary>
    public void PutLast(GardenCell cell, ushort block, byte state) => _garden.PutLast(cell, block, state);

    /// <summary>Keeps plants out of the two rows over the floor within <paramref name="reach"/> columns of the cell's; the
    /// ground and the walls stay as uneven as they are.</summary>
    public void KeepBare(GardenCell cell, int reach)
    {
        for (var du = -reach; du <= reach; du++)
        for (var dv = -reach; dv <= reach; dv++)
        for (var y = StandY; y <= StandY + 1; y++)
            _garden.Bare.Add(new GardenCell(cell.U + du, y, cell.V + dv));
    }

    /// <summary>The nooks of the room's floor, those sure to be reached before it is solved first, and how many of them those
    /// are. Its own comes before any, one in the climb room's moss or a petrified room's stone, which would hide a trodden
    /// clearing or belie the stone, after the others in reach.</summary>
    public (GardenNook[] Nooks, int Reached) NooksOfFloor()
    {
        const int outOfReach = 3;
        var nooks = Layout.NooksOf(Room.Floor).OrderBy(RankOf).ToArray();
        return (nooks, nooks.Count(n => RankOf(n) < outOfReach));

        int RankOf(GardenNook nook)
        {
            if (nook.Room == Room.Index) return 0;
            var room = Layout.Spaces[nook.Room];
            return !IsReachedBefore(room) ? outOfReach : room.IsTall || room.Purpose == GardenRoomPurpose.Falls ? 2 : 1;
        }
    }

    /// <summary>Has any of <paramref name="nooks"/> solve the room, and makes the first easier to see.</summary>
    internal void AskForNook(GardenNook[] nooks)
    {
        Nooks = nooks;
        _garden.Marked.Add(nooks[0]);
    }

    /// <summary>Stands a statue in the room.</summary>
    public void Stand(GardenStatueSpot spot) => _garden.Stand(spot);

    /// <summary>Stands a statue in the room and returns the piece its two cells are.</summary>
    public int AddStatue(GardenStatueSpot spot)
    {
        Stand(spot);
        return AddPiece(new GardenCell(spot.U, spot.Y, spot.V), new GardenCell(spot.U, spot.Y + 1, spot.V));
    }

    /// <summary>Whether something solid may stand in the column: a free one that is not right before the nook's
    /// patch.</summary>
    public bool CanBlock(int u, int v) => IsFree(u, v) && Nook?.IsBeforePatch(u, v) != true;

    /// <summary>Whether one of the room's torches or lamps hangs in the cell.</summary>
    public bool HasLight(GardenCell cell) =>
        GardenLights.TryTorch(Layout, Room, cell.U, cell.Y, cell.V, out _, out _)
        || (cell.Y >= GardenLights.LampY(Room) && GardenLights.IsLampColumn(Layout, Room, cell.U, cell.V));

    /// <summary>Whether a <see cref="GardenPit"/> can be dug under <paramref name="box"/> of the room's floor: its shell must
    /// stay two whole cells off every space and nook round it and under it.</summary>
    public bool CanDig(GardenBox box)
    {
        var pit = GardenPit.Under(box, Room.FloorY);
        foreach (var space in Layout.SpaceArray)
            if (space != Room && IsInTheWay(space.Box, space.FloorY, space.CeilingY)) return false;
        foreach (var nook in Layout.NookArray)
            if (IsInTheWay(nook.Box, nook.FloorY, nook.CeilingY)) return false;
        return true;

        bool IsInTheWay(GardenBox other, int floorY, int ceilingY) =>
            floorY <= Room.FloorY && ceilingY + GardenConfig.ShellBlocks > pit.FloorY
            && !other.IsApart(box, 2 * GardenConfig.ShellBlocks);
    }

    /// <summary>Digs the pit under <paramref name="box"/>, open where nothing is put into it. The floor over it is the room's
    /// turf until something else is put there.</summary>
    public GardenPit Dig(GardenBox box)
    {
        var pit = GardenPit.Under(box, Room.FloorY);
        _garden.Pits.Add(pit);
        return pit;
    }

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

    /// <summary>Whether furniture of <paramref name="blocks"/> hangs or stands anywhere on the floor but on its turf, where a
    /// census (<see cref="TryCountReached"/>) does not look and a player might.</summary>
    public bool HasOffTheTurf(ushort[] blocks)
    {
        foreach (var (cell, packed) in _garden.Cells)
            if (cell.Y > StandY && cell.Y <= Room.FloorY + GardenLayoutBuilder.TallRows
                && Array.IndexOf(blocks, StructureCell.BlockOf(packed)) >= 0) return true;
        return false;
    }

    /// <summary>The columns a step in from the walls, where something may stand without being in anybody's way, of every
    /// place sure to be reached before this room is solved but the rooms a puzzle furnishes: off the doorways' lanes, the murals and
    /// whatever else is furnished.</summary>
    public List<GardenCell> SpotsAlongWalls()
    {
        var spots = new List<GardenCell>();
        foreach (var space in Layout.SpaceArray)
        {
            if (space.Kind is not (GardenSpaceKind.Hub or GardenSpaceKind.Hall or GardenSpaceKind.Room)
                || space.HoldsPuzzle || !IsReachedBefore(space))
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
    public void WantHint(params GardenGlyph[] glyphs) => HintsWanted.Add(new GardenPicture(glyphs));

    /// <summary>Asks for a mural that shows a grid of <paramref name="columns"/> icons a row, its rows from the top
    /// down.</summary>
    public void WantGridHint(int columns, GardenGlyph[] glyphs) => HintsWanted.Add(new GardenPicture(glyphs, columns));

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
        Kind = kind, Room = Room, Pieces = _pieces, PieceBlocks = _pieces.ConvertAll(cells => _garden.LaidAt(cells[^1])),
        Answer = Answer, Panels = _panels, Nooks = Nooks, KeyOver = KeyOver,
    };
}
