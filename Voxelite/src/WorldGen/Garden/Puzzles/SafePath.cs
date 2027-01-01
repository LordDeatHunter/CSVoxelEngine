using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Simulation.Garden.Puzzles;

namespace VoxelEngine.WorldGen.Garden.Puzzles;

/// <summary>
/// The safe path: the middle of the room is a floor of leaf tiles over a shallow pit of thorns (<see cref="GardenPit"/>). One
/// way over them holds, tile after tile from a marked stone to the far side; every other tile gives way a moment after it is
/// stepped on and grows back later. A mural shows the floor from above with the way on it. Beside the tiles a strip of the
/// pit lies open, with two steps back up. The pieces are the tiles, row after row; the answer is the way's tiles in order.
/// </summary>
internal sealed class SafePath : IGardenPuzzle
{
    private const ulong LaySalt = 0x47504154UL;
    // The open strip beside the tiles: a landing somebody can jump from, then two steps up
    private const int WayUpRows = 3;

    public string Name => "path";

    /// <summary>Two murals of two floors could not be told apart.</summary>
    public bool IsOncePerFloor => true;

    public bool Fits(GardenRoomSketch room) => TryPlace(room) != null;

    public void Furnish(GardenRoomSketch room)
    {
        if (TryPlace(room) is not { } place)
            throw new InvalidOperationException($"Room {room.Room.Index} lost the place for its leaf floor.");
        // The last column of the place is the strip with the way up, on the right of the tiles or on their left
        var (rows, columns) = (place.Rows, place.Columns - 1);
        var strip = room.Rng.NextInt(2) == 0 ? columns : -1;
        var shift = strip < 0 ? 1 : 0;
        var pit = room.Dig(place.Box);
        var floorY = room.Room.FloorY;

        for (var row = 0; row < rows; row++)
        for (var column = 0; column < columns; column++)
        {
            var tile = place.CellAt(row, column + shift, floorY);
            room.Put(tile, GardenPuzzleBlocks.PathTile);
            room.Put(tile with { Y = pit.FloorY + 1 }, GardenPuzzleBlocks.Thorns);
            room.Clear(tile with { Y = room.StandY });
            room.AddPiece(tile);
        }
        for (var row = 0; row < rows; row++) LayStrip(room, place.CellAt(row, strip + shift, pit.FloorY + 1), row - (rows - WayUpRows));

        var way = WayOver(rows, columns, room.Rng);
        room.Answer = way.Select(tile => tile.Row * columns + tile.Column).ToArray();
        var start = place.CellAt(-1, way[0].Column + shift, floorY);
        room.Put(start, GardenPuzzleBlocks.StartStone);
        room.Clear(start with { Y = room.StandY });
        room.WantGridHint(columns, Picture(rows, columns, way));
    }

    public LivePuzzle Wake(GardenPuzzleRoom room) => new LiveSafePath(room);

    // A column of the strip from the pit's lowest open cell up: earth under the turf, or from step 0 on the landing and the
    // two steps, open above
    private static void LayStrip(GardenRoomSketch room, GardenCell bottom, int step)
    {
        for (var h = 0; h < GardenPit.Rows; h++)
            if (step < 0 || h < step) room.Put(bottom with { Y = bottom.Y + h }, GardenPalette.Earth);
        room.Clear(bottom with { Y = room.StandY });
        if (step >= 0) room.Clear(bottom with { Y = room.Room.FloorY });
    }

    // The tiles and the strip as one grid in the middle of the room, in any direction it fits and can be dug
    private static GardenGrid? TryPlace(GardenRoomSketch room)
    {
        (int Rows, int Columns)[] sizes = room.Room.Floor == 1 ? [(5, 4)] : [(6, 5), (6, 4), (5, 4)];
        var first = (int)(room.HashOf(LaySalt) & 3);
        foreach (var (rows, columns) in sizes)
            for (var k = 0; k < 4; k++)
            {
                var side = (first + k) & 3;
                if (!GardenGrid.FitsIn(room.Room.FreeArea, side, rows, columns + 1)) continue;
                var grid = GardenGrid.Centered(room.Room.FreeArea, side, rows, columns + 1);
                if (room.CanDig(grid.Box)) return grid;
            }
        return null;
    }

    /// <summary>
    /// A way over the tiles from the first row to the last that goes sideways only in every second row. So two of its tiles
    /// that do not follow each other never lie side by side, and nobody can mistake which is next. The second row always
    /// shifts, so walking straight ahead never works.
    /// </summary>
    internal static List<(int Row, int Column)> WayOver(int rows, int columns, SplitMix64 rng)
    {
        var column = rng.NextInt(columns);
        var way = new List<(int, int)>();
        for (var row = 0; row < rows; row++)
        {
            way.Add((row, column));
            if ((row & 1) == 0) continue;
            var to = rng.NextInt(columns);
            if (row == 1 && to == column) to = (column + 1 + rng.NextInt(columns - 1)) % columns;
            while (column != to)
            {
                column += Math.Sign(to - column);
                way.Add((row, column));
            }
        }
        return way;
    }

    // The floor from above as somebody at the marked stone sees it, the far row on top and the stone below
    private static GardenGlyph[] Picture(int rows, int columns, List<(int Row, int Column)> way)
    {
        var picture = new GardenGlyph[(rows + 1) * columns];
        for (var i = 0; i < picture.Length; i++)
        {
            var row = rows - 1 - i / columns;
            var column = i % columns;
            picture[i] = new GardenGlyph(
                row < 0 ? column == way[0].Column ? GardenIcon.Footprints : GardenIcon.Blank
                : way.Contains((row, column)) ? GardenIcon.SafeTile : GardenIcon.LooseTile);
        }
        return picture;
    }
}
