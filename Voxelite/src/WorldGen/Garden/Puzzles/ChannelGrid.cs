using System;
using System.Collections.Generic;

namespace VoxelEngine.WorldGen.Garden.Puzzles;

/// <summary>
/// The rule of the root channels: a grid of tiles, each with an opening to two or three of its sides, a spring before the
/// first row and a withered root behind the last. Water runs from the spring through every pair of openings that meet
/// (<see cref="Flood"/>). A tile's turn counts quarters clockwise from above; at 0 a straight tile opens to the world's +x
/// and -x, a bend to +x and +z, a tee to all but -z, which is how their pictures are drawn. The same grid serves the
/// furnishing of a room and the living puzzle, which reads it back from the room (<see cref="Of"/>).
/// </summary>
/// <param name="Rows">The tiles from the spring to the root.</param>
/// <param name="Columns">The tiles across, from left to right for somebody looking from the spring to the root.</param>
/// <param name="Along">The side of the world the rows run to: 0 +x, 1 +z, 2 -x, 3 -z.</param>
/// <param name="SpringColumn">The column whose first tile the spring feeds.</param>
/// <param name="RootColumn">The column whose last tile the root drinks from.</param>
/// <param name="Shapes">Each tile's shape, row after row.</param>
internal sealed record ChannelGrid(int Rows, int Columns, int Along, int SpringColumn, int RootColumn, ChannelShape[] Shapes)
{
    internal const int Sides = 4;
    // The numbers of a room's answer before the tiles' first turns, after which come the ones that solve it
    private const int Header = 5;

    // Sides as the grid sees them, clockwise
    internal const int Ahead = 0;
    private const int Right = 1;
    internal const int Back = 2;

    internal int Count => Rows * Columns;

    /// <summary>The tile the root drinks from.</summary>
    internal int LastTile => Count - Columns + RootColumn;

    /// <summary>The grid of a furnished room.</summary>
    internal static ChannelGrid Of(GardenPuzzleRoom room)
    {
        var answer = room.Answer;
        var shapes = new ChannelShape[answer[0] * answer[1]];
        for (var i = 0; i < shapes.Length; i++)
            shapes[i] = (ChannelShape)Array.IndexOf(GardenPuzzleBlocks.Channels, room.PieceBlocks[i]);
        return new ChannelGrid(answer[0], answer[1], answer[2], answer[3], answer[4], shapes);
    }

    /// <summary>The turns a furnished room's tiles were laid with.</summary>
    internal static byte[] FirstTurnsOf(GardenPuzzleRoom room) => TurnsAt(room, Header);

    /// <summary>Turns of a furnished room's tiles that solve it.</summary>
    internal static byte[] SolvingTurnsOf(GardenPuzzleRoom room) => TurnsAt(room, Header + room.Answer[0] * room.Answer[1]);

    /// <summary>The cell of a furnished room's spring: a step before the first tile of its column.</summary>
    internal GardenCell SpringCellOf(GardenPuzzleRoom room)
    {
        var (first, second) = (room.Pieces[SpringColumn][0], room.Pieces[SpringColumn + Columns][0]);
        return first with { U = 2 * first.U - second.U, V = 2 * first.V - second.V };
    }

    private static byte[] TurnsAt(GardenPuzzleRoom room, int from) =>
        Array.ConvertAll(room.Answer[from..(from + room.Answer[0] * room.Answer[1])], turn => (byte)turn);

    /// <summary>What a room keeps as its answer to give all of that back.</summary>
    internal int[] ToAnswer(byte[] first, byte[] solving) =>
    [
        Rows, Columns, Along, SpringColumn, RootColumn, .. Array.ConvertAll(first, turn => (int)turn),
        .. Array.ConvertAll(solving, turn => (int)turn),
    ];

    /// <summary>Runs the water: which tiles are wet at these turns, and whether it reaches the root.</summary>
    internal bool Flood(ReadOnlySpan<byte> turns, bool[] wet)
    {
        Array.Clear(wet);
        if (!Opens(SpringColumn, turns[SpringColumn], Back)) return false;
        var reaches = false;
        var open = new Stack<int>();
        wet[SpringColumn] = true;
        open.Push(SpringColumn);
        while (open.TryPop(out var tile))
            for (var side = 0; side < Sides; side++)
            {
                if (!Opens(tile, turns[tile], side)) continue;
                reaches |= side == Ahead && tile == LastTile;
                if (!TryNeighbor(tile, side, out var next) || wet[next] || !Opens(next, turns[next], side + Back)) continue;
                wet[next] = true;
                open.Push(next);
            }
        return reaches;
    }

    /// <summary>The state byte of a tile's block: its turn, and whether water stands in it.</summary>
    internal static byte StateOf(byte turn, bool isWet) => (byte)(turn + (isWet ? Sides : 0));

    /// <summary>The state byte of the basin's block, its inlet toward the last row: the side the rows run to, and whether
    /// water stands in it.</summary>
    internal byte BasinStateOf(bool isWet) => (byte)(Along + (isWet ? Sides : 0));

    /// <summary>The side of the world a side of the grid is, any number of whole rounds more or less.</summary>
    internal int WorldSideOf(int side) => (side + Along) & (Sides - 1);

    /// <summary>Whether a tile opens to a side of the grid. Each shape's openings are the first ones clockwise from its turn,
    /// but for a straight one's.</summary>
    internal bool Opens(int tile, int turn, int side)
    {
        var from = (side + Along - turn + 2 * Sides) % Sides;
        return Shapes[tile] switch
        {
            ChannelShape.Straight => (from & 1) == 0,
            ChannelShape.Bend => from <= 1,
            _ => from <= 2,
        };
    }

    /// <summary>The tile on a side (0..3) of another; false past the grid's edge.</summary>
    internal bool TryNeighbor(int tile, int side, out int next)
    {
        var (row, column) = Math.DivRem(tile, Columns);
        switch (side)
        {
            case Ahead: row++; break;
            case Right: column++; break;
            case Back: row--; break;
            default: column--; break;
        }
        next = row * Columns + column;
        return row >= 0 && row < Rows && column >= 0 && column < Columns;
    }

    /// <summary>Lays a grid that can be solved: a way from the spring to the root gets the shapes it needs, every other tile
    /// any shape, and all of them a random turn, with which the water does not reach the root yet. Gives the first turns,
    /// and the same with the way's own tiles turned right.</summary>
    internal static (ChannelGrid Grid, byte[] First, byte[] Solving) Lay(int rows, int columns, int along, int springColumn,
        int rootColumn, SplitMix64 rng)
    {
        const float teeShare = 0.25f;
        var shapes = new ChannelShape[rows * columns];
        for (var i = 0; i < shapes.Length; i++) shapes[i] = (ChannelShape)rng.NextInt(3);
        var grid = new ChannelGrid(rows, columns, along, springColumn, rootColumn, shapes);

        var way = grid.ShortestOf(3, rng);
        var right = new byte[way.Count];
        var from = Ahead;
        for (var i = 0; i < way.Count; i++)
        {
            var to = i + 1 < way.Count ? grid.SideTo(way[i], way[i + 1]) : Ahead;
            shapes[way[i]] = rng.NextFloat() < teeShare ? ChannelShape.Tee : from == to ? ChannelShape.Straight : ChannelShape.Bend;
            while (!grid.Opens(way[i], right[i], from + Back) || !grid.Opens(way[i], right[i], to)) right[i]++;
            from = to;
        }

        var turns = new byte[shapes.Length];
        for (var i = 0; i < turns.Length; i++) turns[i] = (byte)rng.NextInt(Sides);
        // Solved by luck: the first tile is turned to where it does not open to the spring
        if (grid.Flood(turns, new bool[turns.Length]))
            while (grid.Opens(springColumn, turns[springColumn], Back)) turns[springColumn] = (byte)((turns[springColumn] + 1) % Sides);
        var solving = (byte[])turns.Clone();
        for (var i = 0; i < way.Count; i++) solving[way[i]] = right[i];
        return (grid, turns, solving);
    }

    // The shortest of a few random ways: long enough to wander, too short to fill the grid
    private List<int> ShortestOf(int tries, SplitMix64 rng)
    {
        List<int>? best = null;
        for (var t = 0; t < tries; t++)
        {
            var way = new List<int> { SpringColumn };
            Wander(way, rng);
            if (best == null || way.Count < best.Count) best = way;
        }
        return best!;
    }

    // Goes on at random without ever crossing itself, and back out of a dead end
    private bool Wander(List<int> way, SplitMix64 rng)
    {
        if (way[^1] == LastTile) return true;
        int[] sides = [0, 1, 2, 3];
        GardenRoomSketch.Shuffle(sides, rng);
        foreach (var side in sides)
        {
            if (!TryNeighbor(way[^1], side, out var next) || way.Contains(next)) continue;
            way.Add(next);
            if (Wander(way, rng)) return true;
            way.RemoveAt(way.Count - 1);
        }
        return false;
    }

    private int SideTo(int tile, int next)
    {
        for (var side = 0; side < Sides; side++)
            if (TryNeighbor(tile, side, out var at) && at == next) return side;
        throw new InvalidOperationException($"Tiles {tile} and {next} do not lie side by side.");
    }
}
