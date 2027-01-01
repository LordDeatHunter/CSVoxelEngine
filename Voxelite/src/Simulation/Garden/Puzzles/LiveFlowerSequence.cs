using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Garden.Puzzles;

namespace VoxelEngine.Simulation.Garden.Puzzles;

/// <summary>
/// The tall flowers at play. The state is how many of them stand open, always the first ones of the order. A touch in turn
/// opens the next with its note; a wrong one opens too, for a moment, and then all close with a falling chord and a
/// thornling jumps out from under every one of them. It lies in the ground while they sulk, so every client has seen it
/// hidden before it rises. A touch on a flower that is open already, or while they sulk, does nothing, so two players never
/// undo each other by a click too many.
/// </summary>
internal sealed class LiveFlowerSequence(GardenPuzzleRoom room) : LivePuzzle(room)
{
    private int _open;
    // The wrong flower now standing open, and for how much longer
    private int _wrong = -1;
    private float _sulk;

    public override bool TakesUse(int piece) => true;

    public override void Use(int piece, bool sneaking, IPuzzleStage stage)
    {
        if (_wrong >= 0 || IsOpen(piece)) return;
        stage.Sound(FlowerOf(piece).Note, Room.Pieces[piece][^1]);
        if (Room.Answer[_open] != piece)
        {
            _wrong = piece;
            _sulk = GardenConfig.FlowerSulkSeconds;
            foreach (var flower in Room.Pieces) stage.HideThornling(flower[0]);
            return;
        }
        _open++;
        if (_open == Room.Answer.Length) Solve();
        else NoteChange();
    }

    public override void Tick(float deltaTime, IPuzzleStage stage)
    {
        if (_wrong < 0) return;
        _sulk -= deltaTime;
        if (_sulk > 0f) return;
        stage.Sound("garden_flowers_close", Room.Pieces[_wrong][^1]);
        foreach (var flower in Room.Pieces) stage.WakeThornling(flower[0]);
        _wrong = -1;
        if (_open == 0) return;
        _open = 0;
        NoteChange();
    }

    public override void Looks(List<(GardenCell Cell, ushort Block, byte State)> looks)
    {
        for (var i = 0; i < Room.Pieces.Count; i++)
            looks.Add((Room.Pieces[i][^1], FlowerOf(i).Upper, IsOpen(i) || i == _wrong ? PuzzleFlower.Open : PuzzleFlower.Closed));
    }

    protected override byte[] CaptureOwn() => _open == 0 || IsSolved ? [] : [(byte)_open];

    protected override bool RestoreOwn(ReadOnlySpan<byte> own)
    {
        if (own.Length > 1 || (own.Length == 1 && own[0] >= Room.Answer.Length)) return false;
        _open = own.IsEmpty ? 0 : own[0];
        return true;
    }

    private bool IsOpen(int piece) => IsSolved || Array.IndexOf(Room.Answer, piece) < _open;

    private PuzzleFlower FlowerOf(int piece) => GardenPuzzleBlocks.FlowerOf(Room.PieceBlocks[piece])!;
}
