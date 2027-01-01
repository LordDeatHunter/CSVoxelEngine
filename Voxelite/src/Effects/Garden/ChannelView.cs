using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Simulation.Garden.Puzzles;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Garden.Puzzles;

namespace VoxelEngine.Effects.Garden;

/// <summary>
/// One room of root channels as this side shows it: which tiles are turning, out of the chunk mesh meanwhile
/// (<see cref="ChunkManager.SwingingCells"/>) and drawn by <c>ChannelPass</c>, and the root as it comes back to life. All of
/// it follows the living puzzle, which every side has. GL-free; main thread only.
/// </summary>
internal sealed class ChannelView
{
    private const float LiftBlocks = 0.1f;

    private readonly ChunkManager _chunks;
    private readonly byte[] _turns;
    private readonly bool[] _moving;
    private readonly List<int> _turned = [];
    private readonly List<int> _landed = [];
    private bool _solved;

    internal ChannelView(ChunkManager chunks, GardenSite site, LiveRootChannels live)
    {
        _chunks = chunks;
        Live = live;
        Tiles = new Vector3[live.Grid.Count];
        for (var i = 0; i < Tiles.Length; i++) Tiles[i] = OriginOf(site, live.Room.Pieces[i][0]);
        Spring = OriginOf(site, live.Spring);
        Basin = OriginOf(site, live.Basin);
        Root = OriginOf(site, live.Root);
        Min = Vector3.Min(Vector3.Min(Tiles[0], Tiles[^1]), Vector3.Min(Spring, Basin));
        Max = Vector3.Max(Vector3.Max(Tiles[0], Tiles[^1]), Vector3.Max(Spring, Root)) + Vector3.One;
        _turns = live.Flow.Turns.ToArray();
        _moving = new bool[Tiles.Length];
        _solved = live.IsSolved;
    }

    internal LiveRootChannels Live { get; }

    /// <summary>The corners of the cells of every tile, the spring, the basin and the root.</summary>
    internal Vector3[] Tiles { get; }
    internal Vector3 Spring { get; }
    internal Vector3 Basin { get; }
    internal Vector3 Root { get; }

    /// <summary>The box round all of them.</summary>
    internal Vector3 Min { get; }
    internal Vector3 Max { get; }

    /// <summary>The tiles somebody turned since the last update, and those that came to rest.</summary>
    internal IReadOnlyList<int> Turned => _turned;
    internal IReadOnlyList<int> Landed => _landed;

    /// <summary>Seconds since the water reached the root, or null when it is not coming to life just now.</summary>
    internal float? Bloom { get; private set; }

    /// <summary>Whether the tile is drawn turning instead of by its chunk.</summary>
    internal bool IsMoving(int tile) => _moving[tile];

    /// <summary>Whether the tile's block is still there: a conquered garden may be mined.</summary>
    internal bool Stands(int tile) => Holds(Tiles[tile], Live.Room.PieceBlocks[tile]);

    internal void Update(float deltaTime)
    {
        _turned.Clear();
        _landed.Clear();
        for (var i = 0; i < Tiles.Length; i++)
        {
            var turns = Live.Flow.IsTurning(i) && Stands(i);
            if (_turns[i] != Live.Flow.Turns[i])
            {
                _turns[i] = Live.Flow.Turns[i];
                if (turns) _turned.Add(i);
            }
            if (turns == _moving[i]) continue;
            _moving[i] = turns;
            if (!turns) _landed.Add(i);
            Hand(Tiles[i], toShow: turns);
        }

        if (Bloom is { } bloom)
        {
            Bloom = bloom + deltaTime < GardenPlayConfig.RootBloomSeconds ? bloom + deltaTime : null;
            if (Bloom == null) Hand(Root, toShow: false);
        }
        if (_solved || !Live.IsSolved) return;
        _solved = true;
        if (!Holds(Root, GardenPuzzleBlocks.WitheredRoot)) return;
        Bloom = 0f;
        Hand(Root, toShow: true);
    }

    /// <summary>Gives every cell back to the chunk mesh.</summary>
    internal void Release()
    {
        for (var i = 0; i < Tiles.Length; i++)
            if (_moving[i]) Hand(Tiles[i], toShow: false);
        Array.Clear(_moving);
        if (Bloom != null) Hand(Root, toShow: false);
        Bloom = null;
    }

    /// <summary>Adds the water that stands in the room.</summary>
    internal void AddWater(ChannelWater water)
    {
        for (var i = 0; i < Tiles.Length; i++)
            if (Stands(i)) water.AddTile(Tiles[i], Live, i);
        if (Holds(Spring, GardenPuzzleBlocks.Spring)) water.AddSpring(Spring, Live);
        if (Holds(Basin, GardenPuzzleBlocks.RootBasin)) water.AddBasin(Basin, Live);
    }

    /// <summary>How far a tile is out of the floor while it is <paramref name="offset"/> quarters off its turn.</summary>
    internal static float LiftOf(float offset) => LiftBlocks * MathF.Sin(MathF.PI * MathUtils.Clamp01(MathF.Abs(offset)));

    /// <summary>The place of a tile's model, centered on its cell, while it is <paramref name="offset"/> quarters off its
    /// turn.</summary>
    internal static Matrix4x4 PoseOf(Vector3 tile, float offset) =>
        Matrix4x4.CreateRotationY(-offset * (MathF.PI / 2f))
        * Matrix4x4.CreateTranslation(tile + new Vector3(0.5f, 0.5f + LiftOf(offset), 0.5f));

    /// <summary>The root <paramref name="seconds"/> into its bloom: whether it is green yet, how big it stands and how far it
    /// leans, in radians. The dry one shivers and draws in; the green one springs up out of it.</summary>
    internal static (bool IsGreen, float Scale, float Lean) RootAt(float seconds)
    {
        const float dry = GardenPlayConfig.RootGreenSeconds;
        if (seconds < dry)
        {
            var share = seconds / dry;
            return (false, 1f - 0.3f * MathUtils.EaseInCubic(share), MathF.Sin(seconds * 46f) * 0.07f * share);
        }
        var grown = MathUtils.Clamp01((seconds - dry) / (GardenPlayConfig.RootBloomSeconds - dry));
        return (true, 0.7f + 0.3f * MathUtils.EaseOutBack(grown), MathF.Sin(grown * 11f) * 0.08f * (1f - grown));
    }

    private bool Holds(Vector3 cell, ushort block)
    {
        var (x, y, z) = cell.BlockCell();
        return _chunks.TryGetCell(x, y, z, out var id, out _) && id == block;
    }

    // Takes a cell out of the chunk mesh, or gives it back
    private void Hand(Vector3 cell, bool toShow)
    {
        var (x, y, z) = cell.BlockCell();
        if (toShow) _chunks.SwingingCells.Add(x, y, z);
        else _chunks.SwingingCells.Remove(x, y, z);
        var chunk = VoxelCoords.ChunkPosOf(cell);
        if (_chunks.Chunks.ContainsKey(chunk)) _chunks.ImmediateRemeshWithBorders(chunk, cell);
    }

    private static Vector3 OriginOf(GardenSite site, GardenCell cell)
    {
        var (x, z) = site.ToWorld(cell.U, cell.V);
        return new Vector3(x, cell.Y, z);
    }
}
