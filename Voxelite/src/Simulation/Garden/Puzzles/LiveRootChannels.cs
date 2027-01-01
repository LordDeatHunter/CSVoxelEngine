using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Garden.Puzzles;

namespace VoxelEngine.Simulation.Garden.Puzzles;

/// <summary>
/// The root channels at play (<see cref="ChannelGrid"/>). A click turns a tile a quarter, a crouched one back, and the water
/// runs on through what is open now (<see cref="ChannelFlow"/>); once it has filled the root's basin the puzzle is solved. The
/// state is every tile's turn, a byte each; nothing once they are as they were laid. Where the water is stays out of it: a
/// puzzle that wakes has it where it ends up, and a client's copy runs its own from the same turns.
/// </summary>
internal sealed class LiveRootChannels : LivePuzzle
{
    private readonly byte[] _first;
    private float _untilSound;

    public LiveRootChannels(GardenPuzzleRoom room) : base(room)
    {
        Grid = ChannelGrid.Of(room);
        _first = ChannelGrid.FirstTurnsOf(room);
        Flow = new ChannelFlow(Grid, _first);
        Spring = Grid.SpringCellOf(room);
        Planter = room.Pieces[^1][0];
        Root = room.Pieces[^1][^1];
        Basin = Planter with { Y = room.Room.FloorY };
    }

    internal ChannelGrid Grid { get; }

    /// <summary>The water and the tiles as they turn, on every side.</summary>
    internal ChannelFlow Flow { get; }

    /// <summary>The cells of the spring, of the basin in the floor, and of the planter and the root over it.</summary>
    internal GardenCell Spring { get; }
    internal GardenCell Basin { get; }
    internal GardenCell Planter { get; }
    internal GardenCell Root { get; }

    public override bool TakesUse(int piece) => piece < Grid.Count;

    public override void Use(int piece, bool sneaking, IPuzzleStage stage)
    {
        if (!TakesUse(piece)) return;
        Flow.Turn(piece, sneaking ? -1 : 1);
        stage.Sound("garden_channel_turn", Room.Pieces[piece][0]);
        NoteChange();
    }

    public override void Tick(float deltaTime, IPuzzleStage stage)
    {
        Flow.Advance(deltaTime);
        _untilSound -= deltaTime;
        if (_untilSound <= 0f && Flow.Front is { } tile)
        {
            stage.Sound("garden_channel_flow", Room.Pieces[tile][0]);
            _untilSound = GardenConfig.ChannelSoundSeconds;
        }
        if (Flow.HasArrived) Solve();
    }

    public override void Mirror(float deltaTime) => Flow.Advance(deltaTime);

    public override void Looks(List<(GardenCell Cell, ushort Block, byte State)> looks)
    {
        for (var i = 0; i < Grid.Count; i++) looks.Add((Room.Pieces[i][0], Room.PieceBlocks[i], StateOf(i)));
        looks.Add((Spring, GardenPuzzleBlocks.Spring, (byte)Grid.Along));
        looks.Add((Basin, GardenPuzzleBlocks.RootBasin, Grid.BasinStateOf(Flow.Basin > 0f)));
        looks.Add((Planter, GardenPuzzleBlocks.RootPlanter, 0));
        looks.Add((Root, GardenPuzzleBlocks.WitheredRoot, (byte)(IsSolved ? 1 : 0)));
    }

    /// <summary>The state byte a tile's block shows, or will once it lies still.</summary>
    internal byte StateOf(int tile) => ChannelGrid.StateOf(Flow.Turns[tile], Flow.IsWet(tile));

    /// <summary>In a world saved before the root had a planter it stands on the turf: it is raised there and then.</summary>
    public override bool MayReplace(ushort standing, ushort look) =>
        base.MayReplace(standing, look)
        || (look == GardenPuzzleBlocks.RootBasin && standing == GardenPalette.Turf)
        || (look == GardenPuzzleBlocks.RootPlanter && standing == GardenPuzzleBlocks.WitheredRoot)
        || (look == GardenPuzzleBlocks.WitheredRoot && standing == BlockType.Air);

    protected override byte[] CaptureOwn() => Flow.Turns.SequenceEqual(_first) ? [] : [.. Flow.Turns];

    protected override bool RestoreOwn(ReadOnlySpan<byte> own)
    {
        if (own.IsEmpty) own = _first;
        if (own.Length != Grid.Count || own.ContainsAnyExceptInRange((byte)0, (byte)(ChannelGrid.Sides - 1))) return false;
        if (!Flow.HasRun)
        {
            Flow.Settle(own);
            return true;
        }
        // Told while somebody watches: the tiles turn there, three quarters being one back
        for (var i = 0; i < own.Length; i++)
        {
            var quarters = (own[i] - Flow.Turns[i]) & (ChannelGrid.Sides - 1);
            if (quarters != 0) Flow.Turn(i, quarters == ChannelGrid.Sides - 1 ? -1 : quarters);
        }
        return true;
    }
}
