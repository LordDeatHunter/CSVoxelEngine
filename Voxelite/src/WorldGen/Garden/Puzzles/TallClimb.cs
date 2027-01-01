using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Structures;
using VoxelEngine.Simulation.Garden.Puzzles;

namespace VoxelEngine.WorldGen.Garden.Puzzles;

/// <summary>
/// The climb of the tall room (<see cref="GardenSpace.IsTall"/>): once round its walls and up, by a vine, over ledges of moss
/// with gaps to jump, off a honey mushroom that throws a body on, up a second vine and over a last gap to the ledge where a
/// flower waits. Standing on that ledge solves the room. The whole floor is moss, onto which a fall does no harm, and
/// a tall room's dressing grows nothing else a body could climb (<see cref="GardenDressing"/>). The one piece is the last ledge with its flower.
/// </summary>
internal sealed class TallClimb : IGardenPuzzle
{
    private const ulong LaySalt = 0x47434C4DUL;
    private const int LeastSide = 9;

    // Places along the ring one column off the walls, from the foot of the first vine on, and rows over the floor. A ledge's
    // top is one row over it. A row up at a time is a jump, two are not
    private static readonly (int From, int To, int Row)[] Ledges = [(1, 3, 4), (7, 9, 5), (15, 17, 5), (19, 21, 10), (25, 27, GoalRow)];
    private static readonly (int At, int From, int To)[] Vines = [(0, 1, 6), (18, 6, 12)];
    private const int GoalRow = 11;
    private const int GoalAt = 26;
    private const int PadAt = 12;
    private const int PadRow = 4;
    // The open rows over a ledge
    private const int HeadRows = 4;

    public string Name => "climb";

    public bool IsOncePerFloor => true;

    public bool TakesTallRoom => true;

    public bool Fits(GardenRoomSketch room) => TryRing(room) != null;

    public void Furnish(GardenRoomSketch room)
    {
        var ring = TryRing(room) ?? throw new InvalidOperationException($"Room {room.Room.Index} lost the place for its climb.");
        var floorY = room.Room.FloorY;
        var box = room.Room.Box;
        for (var u = box.U0; u <= box.U1; u++)
        for (var v = box.V0; v <= box.V1; v++)
            room.Put(new GardenCell(u, floorY, v), GardenPuzzleBlocks.Moss);

        foreach (var (at, from, to) in Vines) HangVine(room, ring, at, floorY + from, floorY + to);
        for (var row = 1; row < PadRow; row++)
            room.PutState(On(ring, PadAt, floorY + row), StructureCell.BlockOf(GardenPalette.UprightRoot),
                StructureCell.StateOf(GardenPalette.UprightRoot));
        room.Put(On(ring, PadAt, floorY + PadRow), GardenPuzzleBlocks.BouncePad);

        var goal = new List<GardenCell>();
        foreach (var (from, to, row) in Ledges)
            for (var at = from; at <= to; at++)
                foreach (var cell in Across(room, ring, at, floorY + row))
                {
                    room.Put(cell, GardenPuzzleBlocks.Moss);
                    ClearOver(room, cell);
                    if (row == GoalRow) goal.Add(cell);
                }
        var flower = On(ring, GoalAt, floorY + GoalRow + 1);
        room.PutState(flower, GardenPuzzleBlocks.CrownFlower, 0);
        goal.Add(flower);
        room.AddPiece([.. goal]);
    }

    public LivePuzzle Wake(GardenPuzzleRoom room) => new LiveTallClimb(room);

    // A strand down from a bunch of leaves that grows out of the wall
    private static void HangVine(GardenRoomSketch room, (int U, int V)[] ring, int at, int fromY, int toY)
    {
        foreach (var cell in Across(room, ring, at, toY + 1)) room.Put(cell, GardenPalette.Leaves);
        for (var y = fromY; y <= toY; y++) room.Put(On(ring, at, y), GardenPuzzleBlocks.ClimbingVine);
    }

    // What somebody on a ledge needs clear, but for the room's own lights
    private static void ClearOver(GardenRoomSketch room, GardenCell ledge)
    {
        for (var h = 1; h <= HeadRows; h++)
        {
            var over = ledge with { Y = ledge.Y + h };
            if (over.Y <= room.Room.CeilingY && !room.IsTaken(over) && !room.HasLight(over)) room.Clear(over);
        }
    }

    private static GardenCell On((int U, int V)[] ring, int at, int y)
    {
        var (u, v) = ring[at % ring.Length];
        return new GardenCell(u, y, v);
    }

    // The ring's cell at a place and the ones between it and the wall, three of them in a corner
    private static IEnumerable<GardenCell> Across(GardenRoomSketch room, (int U, int V)[] ring, int at, int y)
    {
        var (u, v) = ring[at % ring.Length];
        var box = room.Room.Box;
        var du = u == box.U0 + 1 ? -1 : u == box.U1 - 1 ? 1 : 0;
        var dv = v == box.V0 + 1 ? -1 : v == box.V1 - 1 ? 1 : 0;
        yield return new GardenCell(u, y, v);
        if (du != 0) yield return new GardenCell(u + du, y, v);
        if (dv != 0) yield return new GardenCell(u, y, v + dv);
        if (du != 0 && dv != 0) yield return new GardenCell(u + du, y, v + dv);
    }

    // The ring from the foot of the first vine on, in either direction: any place where neither that vine nor the mushroom's
    // stem stands in a doorway's lane or before the nook's patch
    private static (int U, int V)[]? TryRing(GardenRoomSketch room)
    {
        var box = room.Room.Box;
        if (!room.Room.IsTall || box.Width < LeastSide || box.Depth < LeastSide) return null;
        var ring = RingOf(box.Grown(-1));
        var hash = room.HashOf(LaySalt);
        if ((hash & 1) == 0) Array.Reverse(ring);
        var first = (int)((hash >> 1) % (ulong)ring.Length);
        for (var k = 0; k < ring.Length; k++)
        {
            var turned = ring.Select((_, i) => ring[(first + k + i) % ring.Length]).ToArray();
            if (IsOpen(room, turned[0]) && IsOpen(room, turned[PadAt])) return turned;
        }
        return null;
    }

    private static bool IsOpen(GardenRoomSketch room, (int U, int V) at) =>
        !GardenDressing.IsDoorLane(room.Layout, room.Room, at.U, at.V, margin: 0) && room.Nook?.IsBeforePatch(at.U, at.V) != true;

    private static (int U, int V)[] RingOf(GardenBox box)
    {
        var ring = new List<(int U, int V)>();
        for (var u = box.U0; u < box.U1; u++) ring.Add((u, box.V0));
        for (var v = box.V0; v < box.V1; v++) ring.Add((box.U1, v));
        for (var u = box.U1; u > box.U0; u--) ring.Add((u, box.V1));
        for (var v = box.V1; v > box.V0; v--) ring.Add((box.U0, v));
        return [.. ring];
    }
}
