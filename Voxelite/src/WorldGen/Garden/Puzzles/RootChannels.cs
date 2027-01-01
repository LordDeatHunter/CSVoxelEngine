using System;
using System.Collections.Generic;
using VoxelEngine.Simulation.Garden.Puzzles;

namespace VoxelEngine.WorldGen.Garden.Puzzles;

/// <summary>
/// The root channels: stone tiles let into the floor, each with a piece of a channel, between a spring and a withered root in
/// a planter over a dry basin. A click turns a tile a quarter; when the water has run from the spring to the root, the root
/// greens (<see cref="ChannelGrid"/>, <see cref="ChannelFlow"/>). What it wants is to be seen in the room itself, so it asks
/// for no mural and may come twice on a floor. The pieces are the tiles, row after row, and at the end the planter with the
/// root.
/// </summary>
internal sealed class RootChannels : IGardenPuzzle
{
    private const ulong LaySalt = 0x4743484EUL;
    // The columns round the grid, the spring and the root in which nothing grows that could be taken for the root
    private const int BareReach = 2;

    public string Name => "channels";

    public bool Fits(GardenRoomSketch room) => TryPlace(room, out _, out _);

    public void Furnish(GardenRoomSketch room)
    {
        if (!TryPlace(room, out var place, out var rootColumn))
            throw new InvalidOperationException($"Room {room.Room.Index} lost the place for its channels.");
        var (rows, columns) = (place.Rows, place.Columns);
        var springColumn = room.Rng.NextInt(columns);
        var (grid, turns, solving) = ChannelGrid.Lay(rows, columns, (place.Side + room.Turns) & 3, springColumn, rootColumn, room.Rng);
        var wet = new bool[grid.Count];
        grid.Flood(turns, wet);
        for (var i = 0; i < grid.Count; i++)
        {
            var tile = place.CellAt(i / columns, i % columns, room.Room.FloorY);
            room.PutState(tile, GardenPuzzleBlocks.Channels[(int)grid.Shapes[i]], ChannelGrid.StateOf(turns[i], wet[i]));
            room.Clear(tile with { Y = room.StandY });
            room.AddPiece(tile);
            room.KeepBare(tile, BareReach);
        }
        var spring = place.CellAt(-1, springColumn, room.Room.FloorY);
        room.PutState(spring, GardenPuzzleBlocks.Spring, (byte)grid.Along);
        room.Clear(spring with { Y = room.StandY });
        room.KeepBare(spring, BareReach);
        // The root itself is what the rest of the garden is laid out round; it is raised into its planter afterward
        var root = place.CellAt(rows, rootColumn, room.StandY);
        room.PutState(root, GardenPuzzleBlocks.WitheredRoot, 0);
        room.PutLast(root with { Y = room.Room.FloorY }, GardenPuzzleBlocks.RootBasin, grid.BasinStateOf(isWet: false));
        room.PutLast(root, GardenPuzzleBlocks.RootPlanter, 0);
        room.PutLast(root with { Y = root.Y + 1 }, GardenPuzzleBlocks.WitheredRoot, 0);
        room.AddPiece(root, root with { Y = root.Y + 1 });
        room.KeepBare(root, BareReach);
        room.Answer = grid.ToAnswer(turns, solving);
    }

    public LivePuzzle Wake(GardenPuzzleRoom room) => new LiveRootChannels(room);

    // The largest grid with a row to spare before it for the spring and one behind it for the root, which stands on free
    // floor: any of the places it fits
    private static bool TryPlace(GardenRoomSketch room, out GardenGrid place, out int rootColumn)
    {
        (int Rows, int Columns)[] sizes = room.Room.Floor == 1 ? [(3, 3)] : [(5, 4), (4, 4), (3, 4), (3, 3)];
        var area = room.Room.FreeArea;
        var found = new List<(GardenGrid Place, int Root)>();
        foreach (var (rows, columns) in sizes)
        {
            for (var side = 0; side < 4; side++)
            {
                var (width, depth) = (side & 1) == 0 ? (rows, columns) : (columns, rows);
                for (var u = area.U0; u + width - 1 <= area.U1; u++)
                for (var v = area.V0; v + depth - 1 <= area.V1; v++)
                {
                    var grid = new GardenGrid(new GardenBox(u, v, u + width - 1, v + depth - 1), side);
                    var before = grid.ColumnAt(-1, 0);
                    if (!area.Holds(before.U, before.V)) continue;
                    for (var column = 0; column < columns; column++)
                        if (grid.ColumnAt(rows, column) is var (ru, rv) && room.IsFree(ru, rv)) found.Add((grid, column));
                }
            }
            if (found.Count == 0) continue;
            (place, rootColumn) = found[new SplitMix64(room.HashOf(LaySalt)).NextInt(found.Count)];
            return true;
        }
        place = default;
        rootColumn = 0;
        return false;
    }
}
