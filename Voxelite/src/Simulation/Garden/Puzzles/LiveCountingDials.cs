using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Garden.Puzzles;

namespace VoxelEngine.Simulation.Garden.Puzzles;

/// <summary>
/// The dials at play. A right-click turns one a step on, a sneaking one a step back, 0 to 9 and round again; the pull stone
/// checks them all. A wrong answer sets every dial back to 0, so trying them all through is the slow way. The state is the
/// dials' numbers.
/// </summary>
internal sealed class LiveCountingDials(GardenPuzzleRoom room) : LivePuzzle(room)
{
    private const int Numbers = 10;
    private const byte Up = 0;
    private const byte Pulled = 1;

    private readonly byte[] _dials = new byte[room.Answer.Length];
    private float _pulled;

    private int PullStone => Room.Pieces.Count - 1;

    public override bool TakesUse(int piece) => true;

    public override void Use(int piece, bool sneaking, IPuzzleStage stage)
    {
        var at = Room.Pieces[piece][0];
        if (piece != PullStone)
        {
            _dials[piece] = (byte)((_dials[piece] + (sneaking ? Numbers - 1 : 1)) % Numbers);
            stage.Sound("garden_dial_turn", at);
            NoteChange();
            return;
        }
        if (_pulled > 0f) return;
        _pulled = GardenConfig.PullStoneSeconds;
        stage.Sound("garden_pull_stone", at);
        if (IsRight())
        {
            Solve();
            return;
        }
        stage.Sound("garden_flowers_close", at);
        if (!Array.Exists(_dials, d => d != 0)) return;
        Array.Clear(_dials);
        NoteChange();
    }

    public override void Tick(float deltaTime, IPuzzleStage stage) => _pulled = MathF.Max(0f, _pulled - deltaTime);

    public override void Looks(List<(GardenCell Cell, ushort Block, byte State)> looks) =>
        looks.Add((Room.Pieces[PullStone][0], GardenPuzzleBlocks.PullStone, _pulled > 0f ? Pulled : Up));

    public override GardenIcon FaceOf(int piece) => GardenIcon.Digit0 + _dials[piece];

    protected override byte[] CaptureOwn() => Array.Exists(_dials, d => d != 0) ? [.. _dials] : [];

    protected override bool RestoreOwn(ReadOnlySpan<byte> own)
    {
        if (own.Length != 0 && own.Length != _dials.Length) return false;
        foreach (var number in own)
            if (number >= Numbers) return false;
        Array.Clear(_dials);
        own.CopyTo(_dials);
        return true;
    }

    private bool IsRight()
    {
        for (var i = 0; i < _dials.Length; i++)
            if (_dials[i] != Room.Answer[i]) return false;
        return true;
    }
}
