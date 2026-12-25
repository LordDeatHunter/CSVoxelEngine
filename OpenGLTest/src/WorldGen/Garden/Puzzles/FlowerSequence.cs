using System;
using System.Linq;
using VoxelEngine.Simulation.Garden.Puzzles;

namespace VoxelEngine.WorldGen.Garden.Puzzles;

/// <summary>
/// Tall flowers scattered over the room, each of its own color and shape: touched in the right order they stay open, a
/// wrong one closes them all. A mural elsewhere on the floor shows them in their order, numbered by dots. The order is the
/// floor's, not the room's, so where two rooms of a floor hold flowers either mural is right for both.
/// </summary>
public sealed class FlowerSequence : IGardenPuzzle
{
    private const int UpstairsFlowers = 4;
    private const ulong OrderSalt = 0x464C4FUL;

    public string Name => "flowers";

    // Even the smallest room holds six, side by side if need be
    public bool Fits(GardenRoomSketch room) => true;

    public void Furnish(GardenRoomSketch room)
    {
        var all = GardenPuzzleBlocks.Flowers;
        var order = room.FloorRng(OrderSalt);
        var count = room.Room.Floor == 1 ? UpstairsFlowers : UpstairsFlowers + 1 + order.NextInt(all.Length - UpstairsFlowers);
        // The kinds on this floor, in the order that solves it
        var kinds = Enumerable.Range(0, all.Length).ToArray();
        GardenRoomSketch.Shuffle(kinds, order);
        kinds = kinds[..count];

        // The pieces go by kind, so a piece's number says nothing about its turn
        var pieces = kinds.Order().ToArray();
        var columns = room.PickColumns(count);
        for (var i = 0; i < count; i++)
        {
            var (u, v) = columns[i];
            var lower = new GardenCell(u, room.StandY, v);
            var upper = lower with { Y = lower.Y + 1 };
            room.Put(lower, all[pieces[i]].Lower);
            room.Put(upper, all[pieces[i]].Upper);
            room.AddPiece(lower, upper);
        }
        room.Answer = Array.ConvertAll(kinds, kind => Array.IndexOf(pieces, kind));
        room.WantHint(kinds.Select((kind, turn) => new GardenGlyph(all[kind].Icon, turn + 1)).ToArray());
    }

    public LivePuzzle Wake(GardenPuzzleRoom room) => new LiveFlowerSequence(room);
}
