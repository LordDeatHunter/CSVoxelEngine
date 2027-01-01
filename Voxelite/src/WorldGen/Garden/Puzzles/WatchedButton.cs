using System;
using VoxelEngine.Simulation.Garden.Puzzles;
using VoxelEngine.WorldGen.Garden.Statues;

namespace VoxelEngine.WorldGen.Garden.Puzzles;

/// <summary>
/// The watching statues (<see cref="WatchingStatues"/>) in a room of their own: several stone buttons lie on its floor, all
/// alike, and they all stare at the one that solves it. A mural shows a statue, an eye and a button. The pieces are the
/// buttons, and the answer is the one they look at. What <see cref="Fits"/> says of a room must not change: saved gardens were
/// dealt by it.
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
        room.Answer = [AddButton(room, laid.Button)];
        foreach (var decoy in laid.Decoys) AddButton(room, decoy);
        foreach (var (u, y, v) in laid.Tufts) room.Put(new GardenCell(u, y, v), GardenPuzzleBlocks.Tuft);
        room.WantHint(new GardenGlyph(GardenIcon.Statue), new GardenGlyph(GardenIcon.Eye), new GardenGlyph(GardenIcon.ArrowRight),
            new GardenGlyph(GardenIcon.Button));
    }

    public LivePuzzle Wake(GardenPuzzleRoom room) => new LiveWatchedButton(room);

    private static int AddButton(GardenRoomSketch room, (int U, int Y, int V) at)
    {
        var cell = new GardenCell(at.U, at.Y, at.V);
        room.Put(cell, GardenPuzzleBlocks.Button);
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
