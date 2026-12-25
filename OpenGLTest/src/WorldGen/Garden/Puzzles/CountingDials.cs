using System;
using System.Collections.Generic;
using VoxelEngine.Simulation.Garden.Puzzles;

namespace VoxelEngine.WorldGen.Garden.Puzzles;

/// <summary>
/// Two or three dials in a row, each under a stone that shows a thing, and a stone to pull: the answer is how many of each
/// thing stand on the whole floor. It sets most of those things out itself, in the halls, the hub and the rooms sure to be
/// reached before it, and may ask for the tall flowers of another puzzle and for the garden's statues too. Its answer is a
/// census of the furniture's own cells, and only things nobody can cut, move or add are asked for
/// (<see cref="GardenThing"/>), so it always stays right.
/// A thing that also grows up a wall somewhere (the climb's pads) is not asked for on that floor: nobody could say whether
/// those count. Another feature's things join by a row in <see cref="GardenPuzzleBlocks.Things"/>.
/// </summary>
public sealed class CountingDials : IGardenPuzzle
{
    // The things on the floor stand at least this far apart, so none is overlooked behind another
    private const int ThingGap = 2;

    public string Name => "counting";
    public bool LaysLast => true;
    public bool IsOncePerFloor => true;

    public bool Fits(GardenRoomSketch room) => TryRow(room, DialsOf(room), out _, out _, out _);

    public void Furnish(GardenRoomSketch room)
    {
        var dials = DialsOf(room);
        if (!TryRow(room, dials, out var wall, out var depth, out var left))
            throw new InvalidOperationException($"Room {room.Room.Index} lost the place for its dials.");

        List<GardenThing> things =
            [.. GardenPuzzleBlocks.Things, new GardenThing(GardenIcon.AnyFlower, GardenPuzzleBlocks.FlowerThings, IsSetOut: false)];
        things.RemoveAll(t => t.IsSetOut ? room.HasOffTheTurf(t.Blocks) : !CanAsk(room, t));
        GardenRoomSketch.Shuffle(things, room.Rng);
        things.RemoveRange(dials, things.Count - dials);
        SetOut(room, things.FindAll(t => t.IsSetOut));

        room.Answer = new int[dials];
        for (var i = 0; i < dials; i++)
        {
            room.TryCountReached(things[i].Blocks, out room.Answer[i]);
            var dial = CellOf(room, wall, depth, left, i);
            var sign = dial with { Y = dial.Y + 1 };
            room.Put(dial, GardenPuzzleBlocks.Dial);
            room.Put(sign, GardenPuzzleBlocks.SignStone);
            var piece = room.AddPiece(dial, sign);
            room.AddPanel(dial, [new GardenGlyph(GardenIcon.Digit0)], piece);
            room.AddPanel(sign, [new GardenGlyph(things[i].Icon)]);
        }
        // The stone to pull stands a step to the right of the last dial, and is the last piece
        var pull = CellOf(room, wall, depth, left, dials + 1);
        room.Put(pull, GardenPuzzleBlocks.PullStone);
        room.AddPiece(pull);
    }

    public LivePuzzle Wake(GardenPuzzleRoom room) => new LiveCountingDials(room);

    // Whether somebody else's things are all in reach, and neither too few nor too many
    private static bool CanAsk(GardenRoomSketch room, GardenThing thing) =>
        room.TryCountReached(thing.Blocks, out var count) && count is >= GardenConfig.LeastCount and <= GardenConfig.MostCount;

    private static int DialsOf(GardenRoomSketch room) => room.Room.Floor == 1 ? 2 : 3;

    // The at-th cell of the row, left to right for somebody who looks at it with their back to the room
    private static GardenCell CellOf(GardenRoomSketch room, GardenFace wall, int depth, int left, int at)
    {
        var (u, v) = wall.ColumnAt(depth, left + wall.Rightward * at);
        return new GardenCell(u, room.StandY, v);
    }

    // A free row for the dials, a gap and the pull stone along a side of the open floor, against its edge or one step in.
    // The middle and the lanes never take every one of those, not even in the smallest room.
    private static bool TryRow(GardenRoomSketch room, int dials, out GardenFace wall, out int depth, out int left)
    {
        var length = dials + 2;
        for (depth = -1; depth >= -2; depth--)
        for (var side = 0; side < 4; side++)
        {
            wall = new GardenFace(room.Room.FreeArea, side);
            var (from, to) = wall.Span;
            for (var at = from; at + length - 1 <= to; at++)
            {
                left = wall.Rightward > 0 ? at : at + length - 1;
                var free = true;
                for (var i = 0; i < length && free; i++)
                {
                    var cell = CellOf(room, wall, depth, left, i);
                    free = room.IsFree(cell.U, cell.V);
                }
                if (free) return true;
            }
        }
        wall = default;
        left = 0;
        return false;
    }

    // Sets the things out over the floor: two of each first, so that a crowded floor still has some of every one
    private static void SetOut(GardenRoomSketch room, List<GardenThing> things)
    {
        var first = new List<GardenThing>();
        var more = new List<GardenThing>();
        foreach (var thing in things)
        {
            var count = GardenConfig.LeastCount + room.Rng.NextInt(GardenConfig.MostSetOut - GardenConfig.LeastCount + 1);
            for (var i = 0; i < count; i++) (i < GardenConfig.LeastCount ? first : more).Add(thing);
        }
        GardenRoomSketch.Shuffle(more, room.Rng);
        first.AddRange(more);

        var spots = room.SpotsAlongWalls();
        GardenRoomSketch.Shuffle(spots, room.Rng);
        var taken = new List<GardenCell>();
        foreach (var thing in first)
        {
            var at = spots.FindIndex(s => taken.TrueForAll(t => Math.Max(Math.Abs(t.U - s.U), Math.Abs(t.V - s.V)) >= ThingGap));
            if (at < 0) return;
            room.Put(spots[at], thing.Blocks[0]);
            taken.Add(spots[at]);
            spots.RemoveAt(at);
        }
    }
}
