using System;
using VoxelEngine.Simulation.Garden.Puzzles;
using VoxelEngine.WorldGen.Garden.Statues;

namespace VoxelEngine.WorldGen.Garden.Puzzles;

/// <summary>
/// The holding statues (<see cref="HoldingStatues"/>) in a room of their own: three with their arms out under a moon, a sun
/// and a star, each wanting one plant, told by a mural with a row for each: its sign, then its plant. A few of every wanted
/// plant grow along the walls of places that are reached before the room is solved, so nobody has to leave the garden for
/// one. The answer is the wanted items, in the order of the statues, which are its pieces.
/// </summary>
internal sealed class StatueGifts : IGardenPuzzle
{
    private const ulong LaySalt = 0x47474946UL;
    private const int LayTries = 8;
    // The places along the walls there must be for the plants, more than are used: murals take some later
    private const int LeastSpots = 16;

    public string Name => "holding";

    /// <summary>Two rooms would quarrel over one set of plants, and their murals could not be told apart.</summary>
    public bool IsOncePerFloor => true;

    public bool Fits(GardenRoomSketch room) => TryLay(room) != null && room.SpotsAlongWalls().Count >= LeastSpots;

    public void Furnish(GardenRoomSketch room)
    {
        var laid = TryLay(room) ?? throw new InvalidOperationException($"Room {room.Room.Index} lost the place for its statues.");
        room.Answer = new int[laid.Statues.Count];
        var hint = new GardenGlyph[2 * laid.Statues.Count];
        for (var i = 0; i < laid.Statues.Count; i++)
        {
            room.AddStatue(laid.Statues[i]);
            room.Answer[i] = laid.Wanted[i];
            hint[2 * i] = new GardenGlyph(SignIcon(laid.Statues[i].Sign));
            hint[2 * i + 1] = new GardenGlyph(GardenIcon.HoneyMushroom + (byte)HoldingStatues.OfferingOf(laid.Wanted[i]));
        }
        room.WantGridHint(2, hint);
        Plant(room, laid);
    }

    public LivePuzzle Wake(GardenPuzzleRoom room) => new LiveStatueGifts(room);

    // The first try whose statues stand on open floor and before no hidden nook
    private static HoldingStatues? TryLay(GardenRoomSketch room)
    {
        for (var t = 0; t < LayTries; t++)
        {
            var laid = HoldingStatues.Lay(room.Layout, room.Room, room.HashOf(LaySalt + (ulong)t));
            var isClear = true;
            foreach (var statue in laid.Statues) isClear &= room.CanBlock(statue.U, statue.V);
            if (isClear) return laid;
        }
        return null;
    }

    // One of each kind after the other, so every kind has its place before any has a second
    private static void Plant(GardenRoomSketch room, HoldingStatues laid)
    {
        var spots = room.SpotsAlongWalls();
        if (spots.Count < laid.Wanted.Count)
            throw new InvalidOperationException($"No place for the plants the statues of room {room.Room.Index} want.");
        GardenRoomSketch.Shuffle(spots, room.Rng);
        var count = Math.Min(spots.Count, laid.Wanted.Count * GardenConfig.GiftCopies);
        for (var i = 0; i < count; i++) room.Put(spots[i], laid.Wanted[i % laid.Wanted.Count]);
    }

    private static GardenIcon SignIcon(StatueSign sign) => sign switch
    {
        StatueSign.Moon => GardenIcon.Moon,
        StatueSign.Sun => GardenIcon.Sun,
        _ => GardenIcon.Star,
    };
}
