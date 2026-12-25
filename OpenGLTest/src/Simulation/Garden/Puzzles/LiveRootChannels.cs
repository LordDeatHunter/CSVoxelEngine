using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Garden.Puzzles;

namespace VoxelEngine.Simulation.Garden.Puzzles;

/// <summary>
/// The root channels at play (<see cref="ChannelGrid"/>). A click turns a tile a quarter, a crouched one back, and the water
/// follows at once. The state is every tile's turn, a byte each; nothing once they are as they were laid.
/// </summary>
internal sealed class LiveRootChannels : LivePuzzle
{
    private readonly ChannelGrid _grid;
    private readonly byte[] _first;
    private readonly byte[] _turns;
    private readonly bool[] _wet;

    public LiveRootChannels(GardenPuzzleRoom room) : base(room)
    {
        _grid = ChannelGrid.Of(room);
        _first = ChannelGrid.FirstTurnsOf(room);
        _turns = [.. _first];
        _wet = new bool[_grid.Count];
        _grid.Flood(_turns, _wet);
    }

    public override bool TakesUse(int piece) => piece < _grid.Count;

    public override void Use(int piece, bool sneaking, IPuzzleStage stage)
    {
        if (!TakesUse(piece)) return;
        var before = WetCount();
        _turns[piece] = (byte)((_turns[piece] + (sneaking ? ChannelGrid.Sides - 1 : 1)) % ChannelGrid.Sides);
        var reaches = _grid.Flood(_turns, _wet);
        stage.Sound("garden_channel_turn", Room.Pieces[piece][0]);
        if (WetCount() > before) stage.Sound("garden_channel_flow", Room.Pieces[piece][0]);
        if (reaches) Solve();
        else NoteChange();
    }

    public override void Looks(List<(GardenCell Cell, ushort Block, byte State)> looks)
    {
        for (var i = 0; i < _grid.Count; i++)
            looks.Add((Room.Pieces[i][0], Room.PieceBlocks[i], ChannelGrid.StateOf(_turns[i], _wet[i])));
        looks.Add((Room.Pieces[^1][0], GardenPuzzleBlocks.WitheredRoot, (byte)(IsSolved ? 1 : 0)));
    }

    protected override byte[] CaptureOwn() => _turns.AsSpan().SequenceEqual(_first) ? [] : [.. _turns];

    protected override bool RestoreOwn(ReadOnlySpan<byte> own)
    {
        if (own.IsEmpty) own = _first;
        if (own.Length != _turns.Length || own.ContainsAnyExceptInRange((byte)0, (byte)(ChannelGrid.Sides - 1))) return false;
        own.CopyTo(_turns);
        _grid.Flood(_turns, _wet);
        return true;
    }

    private int WetCount() => _wet.AsSpan().Count(true);
}
