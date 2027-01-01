using System.Collections.Generic;
using System.Linq;
using VoxelEngine.WorldGen.Garden.Statues;

namespace VoxelEngine.WorldGen.Garden.Puzzles;

/// <summary>
/// Everything the puzzles put into a garden (<see cref="GardenFurnisher"/>): the cells that win over the dressing and the
/// walls, the puzzle rooms, the hints, the statues, the pits under a floor. A pure function of the site, built once and never
/// changed; what players did to it is in the world's cells and in the living puzzles.
/// </summary>
public sealed class GardenFurniture
{
    private readonly Dictionary<GardenCell, int> _cells;
    private readonly HashSet<GardenCell> _bare;
    private readonly Dictionary<GardenCell, (GardenPuzzleRoom Room, int Piece)> _pieces = [];

    internal GardenFurniture(GardenSketch sketch, GardenPuzzleRoom[] puzzles, GardenHint[] hints)
    {
        _cells = sketch.Cells;
        foreach (var (cell, written) in sketch.Last) _cells[cell] = written;
        _bare = sketch.Bare;
        Statues = [.. sketch.Statues];
        PitArray = [.. sketch.Pits];
        Puzzles = puzzles;
        Hints = hints;
        Petrified = [.. puzzles.Where(p => p.Kind is Waterfall).Select(p => new PetrifiedRoom(p))];
        foreach (var room in puzzles)
            for (var i = 0; i < room.Pieces.Count; i++)
                foreach (var cell in room.Pieces[i]) _pieces[cell] = (room, i);
    }

    /// <summary>The puzzle rooms in the order they were furnished: each can be solved with what lies in reach once those
    /// before it on its floor are (<see cref="GardenReach"/>).</summary>
    public IReadOnlyList<GardenPuzzleRoom> Puzzles { get; }

    /// <summary>The murals.</summary>
    public IReadOnlyList<GardenHint> Hints { get; }

    /// <summary>The rooms turned to stone but round their water.</summary>
    internal PetrifiedRoom[] Petrified { get; }

    /// <summary>Every statue: the quiet rooms' and the puzzles'.</summary>
    internal IReadOnlyList<GardenStatueSpot> Statues { get; }

    /// <summary>The pits under the rooms' floors.</summary>
    public IReadOnlyList<GardenPit> Pits => PitArray;
    internal GardenPit[] PitArray { get; }

    /// <summary>The furnished cells, each with its packed block and state.</summary>
    internal IReadOnlyDictionary<GardenCell, int> Cells => _cells;

    /// <summary>The furniture's cell, which may be open air it keeps clear; false where it has no say.</summary>
    internal bool TryGetCell(int u, int y, int v, out int cell) => _cells.TryGetValue(new GardenCell(u, y, v), out cell);

    /// <summary>Whether no plant may grow in the cell.</summary>
    internal bool IsBare(int u, int y, int v) => _bare.Contains(new GardenCell(u, y, v));

    /// <summary>The puzzle of room <paramref name="room"/>, or null.</summary>
    public GardenPuzzleRoom? PuzzleOf(int room) => Puzzles.FirstOrDefault(p => p.Room.Index == room);

    /// <summary>The puzzle and the piece the cell belongs to.</summary>
    public bool TryFindPiece(GardenCell cell, out GardenPuzzleRoom room, out int piece)
    {
        var found = _pieces.TryGetValue(cell, out var at);
        (room, piece) = at;
        return found;
    }
}
