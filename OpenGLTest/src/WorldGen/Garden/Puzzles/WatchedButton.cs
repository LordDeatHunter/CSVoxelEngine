using System;
using VoxelEngine.Simulation.Garden.Puzzles;
using VoxelEngine.WorldGen.Garden.Statues;

namespace VoxelEngine.WorldGen.Garden.Puzzles;

/// <summary>
/// The watching statues (<see cref="WatchingStatues"/>) in a room of their own: they all stare at one spot, where one tuft of
/// many hides a stone button. A mural shows a statue, an eye and a tuft. The pieces are the button and the tufts that hide
/// nothing; the answer is the button's.
/// </summary>
internal sealed class WatchedButton : IGardenPuzzle
{
    private const ulong LaySalt = 0x47574154UL;
    private const int LayTries = 8;

    public string Name => "watching";

    public bool IsOncePerFloor => true;

    public bool Fits(GardenRoomSketch room) => TryLay(room) != null;

    public void Furnish(GardenRoomSketch room)
    {
        var laid = TryLay(room) ?? throw new InvalidOperationException($"Room {room.Room.Index} lost the place for its statues.");
        foreach (var statue in laid.Statues) room.Stand(statue);
        room.Answer = [AddTuft(room, laid.Button, GardenPuzzleBlocks.ButtonHidden)];
        foreach (var tuft in laid.Tufts) AddTuft(room, tuft, GardenPuzzleBlocks.Tuft);
        room.WantHint(new GardenGlyph(GardenIcon.Statue), new GardenGlyph(GardenIcon.Eye), new GardenGlyph(GardenIcon.ArrowRight),
            new GardenGlyph(GardenIcon.Tuft));
    }

    public LivePuzzle Wake(GardenPuzzleRoom room) => new LiveWatchedButton(room);

    private static int AddTuft(GardenRoomSketch room, (int U, int Y, int V) at, ushort block)
    {
        var cell = new GardenCell(at.U, at.Y, at.V);
        room.Put(cell, block);
        return room.AddPiece(cell);
    }

    private static WatchingStatues? TryLay(GardenRoomSketch room)
    {
        for (var t = 0; t < LayTries; t++)
        {
            if (WatchingStatues.Lay(room.Layout, room.Room, room.HashOf(LaySalt + (ulong)t)) is not { } laid) continue;
            var isClear = true;
            foreach (var statue in laid.Statues) isClear &= room.CanBlock(statue.U, statue.V);
            if (isClear) return laid;
        }
        return null;
    }
}
