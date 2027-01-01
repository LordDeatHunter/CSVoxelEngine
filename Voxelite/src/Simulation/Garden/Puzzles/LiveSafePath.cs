using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Garden.Puzzles;

namespace VoxelEngine.Simulation.Garden.Puzzles;

/// <summary>
/// The safe path at play. Stepping onto the next tile of the way lights it and it holds; stepping onto any other that is not
/// lit makes it give way after <see cref="GardenConfig.TileHoldSeconds"/>, and it grows back after
/// <see cref="GardenConfig.TileRegrowSeconds"/>. So the last tile only counts with every one before it trodden, whoever
/// jumps, glides or walks round to it. The lit way goes out once nobody is on it. All of that lasts a moment: only the
/// solved puzzle is remembered, and then every tile stands.
/// </summary>
internal sealed class LiveSafePath(GardenPuzzleRoom room) : LivePuzzle(room)
{
    /// <summary>The tile's stages.</summary>
    internal const byte Whole = 0;
    internal const byte GivingWay = 1;
    internal const byte Lit = 2;

    // Seconds since a wrong step on each tile, below zero for one that stands
    private readonly float[] _failing = NoneFailing(room.Pieces.Count);
    // How many tiles of the way are lit, and for how long nobody has been on them
    private int _lit;
    private float _empty;

    public override void Step(int piece, IPuzzleStage stage)
    {
        var place = Array.IndexOf(Room.Answer, piece);
        if (_failing[piece] >= 0f || (place >= 0 && place < _lit)) return;
        if (place != _lit)
        {
            _failing[piece] = 0f;
            stage.Sound("garden_rustle", Room.Pieces[piece][0]);
            return;
        }
        _lit++;
        _empty = 0f;
        stage.Sound("garden_tile_light", Room.Pieces[piece][0]);
        if (_lit == Room.Answer.Length) Solve();
    }

    public override void Tick(float deltaTime, IPuzzleStage stage)
    {
        if (IsSolved) return;
        for (var i = 0; i < _failing.Length; i++)
        {
            if (_failing[i] < 0f) continue;
            var stood = !IsGone(i);
            _failing[i] += deltaTime;
            if (stood && IsGone(i)) stage.Sound("garden_tile_fall", Room.Pieces[i][0]);
            if (_failing[i] >= GardenConfig.TileHoldSeconds + GardenConfig.TileRegrowSeconds) _failing[i] = -1f;
        }
        if (_lit == 0) return;
        _empty = IsAnyoneOnTheWay(stage) ? 0f : _empty + deltaTime;
        if (_empty < GardenConfig.PathLapseSeconds) return;
        _lit = 0;
        stage.Sound("garden_flowers_close", Room.Pieces[Room.Answer[0]][0]);
    }

    public override void Looks(List<(GardenCell Cell, ushort Block, byte State)> looks)
    {
        for (var i = 0; i < _failing.Length; i++)
        {
            var place = Array.IndexOf(Room.Answer, i);
            var isLit = place >= 0 && (IsSolved || place < _lit);
            if (!IsSolved && IsGone(i)) looks.Add((Room.Pieces[i][0], BlockType.Air, 0));
            else looks.Add((Room.Pieces[i][0], GardenPuzzleBlocks.PathTile, isLit ? Lit : !IsSolved && _failing[i] >= 0f ? GivingWay : Whole));
        }
    }

    /// <summary>The tiles come and go, so either takes the other's place.</summary>
    public override bool MayReplace(ushort standing, ushort look) =>
        standing == GardenPuzzleBlocks.PathTile || standing == BlockType.Air;

    private static float[] NoneFailing(int count)
    {
        var failing = new float[count];
        Array.Fill(failing, -1f);
        return failing;
    }

    private bool IsGone(int tile) => _failing[tile] >= GardenConfig.TileHoldSeconds;

    private bool IsAnyoneOnTheWay(IPuzzleStage stage)
    {
        for (var i = 0; i < _lit; i++)
        {
            var tile = Room.Pieces[Room.Answer[i]][0];
            if (stage.IsBodyIn(tile with { Y = tile.Y + 1 })) return true;
        }
        return false;
    }
}
