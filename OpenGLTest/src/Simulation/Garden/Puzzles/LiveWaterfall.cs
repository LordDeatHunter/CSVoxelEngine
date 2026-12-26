using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Garden.Puzzles;

namespace VoxelEngine.Simulation.Garden.Puzzles;

/// <summary>
/// The waterfall room at play. A right-click on the pedestal hands out the petrified key as an item, and a petrified key in
/// the water, this one or any other, finishes the room (<see cref="GardenPuzzles.TakeKey"/>), whose small key then floats
/// over the pool. Whatever became of the item, the
/// pedestal's key grows back after a while, so it can be burned, lost or carried off without locking anything; one too many
/// is only a stone. The state is one byte while the pedestal is bare.
/// </summary>
internal sealed class LiveWaterfall(GardenPuzzleRoom room) : LivePuzzle(room)
{
    private bool _taken;
    private float _untilBack;

    public override bool TakesUse(int piece) => piece == Waterfall.PedestalPiece && !_taken;

    public override void Use(int piece, bool sneaking, IPuzzleStage stage)
    {
        if (!TakesUse(piece)) return;
        var at = Room.Pieces[piece][0];
        _taken = true;
        _untilBack = GardenPlayConfig.PetrifiedKeySeconds;
        stage.Drop(WaterfallBlocks.KeyItem, at);
        stage.Sound("garden_petrified_crack", at);
        NoteChange();
    }

    public override void Tick(float deltaTime, IPuzzleStage stage)
    {
        if (!_taken || IsSolved) return;
        _untilBack -= deltaTime;
        if (_untilBack > 0f) return;
        _taken = false;
        stage.Sound("garden_petrified_crack", Room.Pieces[Waterfall.PedestalPiece][0]);
        NoteChange();
    }

    public override bool WantsKey(int piece) => piece == Waterfall.WaterPiece && !IsSolved;

    public override void TakeKey() => Solve();

    public override void Looks(List<(GardenCell Cell, ushort Block, byte State)> looks) =>
        looks.Add((Room.Pieces[Waterfall.PedestalPiece][0], WaterfallBlocks.Pedestal,
            _taken || IsSolved ? WaterfallBlocks.KeyGone : WaterfallBlocks.KeyThere));

    protected override byte[] CaptureOwn() => _taken ? [1] : [];

    protected override bool RestoreOwn(ReadOnlySpan<byte> own)
    {
        if (own.Length > 1 || (own.Length == 1 && own[0] != 1)) return false;
        _taken = own.Length == 1;
        // The wait is not remembered: it starts over
        _untilBack = GardenPlayConfig.PetrifiedKeySeconds;
        return true;
    }
}
