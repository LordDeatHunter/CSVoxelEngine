using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Garden.Puzzles;

namespace VoxelEngine.Simulation.Garden.Puzzles;

/// <summary>
/// The water of the root channels while it runs: where <see cref="ChannelGrid.Flood"/> says which tiles are wet in the end,
/// this says when. A tile fills from the side the water comes in by and only then feeds the next, one that is cut off drains,
/// and a tile that turns lets nothing through until it lies still. Runs in steps of a fixed length from the turns alone, so
/// the side that runs the world and every client, told nothing but the turns, see the same water. GL-free.
/// </summary>
internal sealed class ChannelFlow
{
    private const float StepSeconds = 1f / 60f;
    // How high the first water in a dry tile stands
    private const float FirstLevel = 0.35f;
    private const int Dry = -1;

    private struct Tile
    {
        public float Fill;
        public float Level;
        public int Entry;
        // The quarters it lay off its turn when it was last turned, and the seconds since
        public float From;
        public float Since;
    }

    private readonly ChannelGrid _grid;
    private readonly byte[] _turns;
    private readonly Tile[] _tiles;
    // The side each tile is fed from in this step, Dry for none
    private readonly int[] _fedFrom;
    private readonly Queue<int> _reached = new();
    private float _spare;
    private bool _isStill;

    internal ChannelFlow(ChannelGrid grid, ReadOnlySpan<byte> turns)
    {
        _grid = grid;
        _turns = new byte[grid.Count];
        _tiles = new Tile[grid.Count];
        _fedFrom = new int[grid.Count];
        Settle(turns);
    }

    /// <summary>Every tile's turn, whether or not it lies there yet.</summary>
    internal ReadOnlySpan<byte> Turns => _turns;

    /// <summary>Whether time ever passed for it.</summary>
    internal bool HasRun { get; private set; }

    /// <summary>How full the root's basin is, 0 to 1.</summary>
    internal float Basin { get; private set; }

    /// <summary>Whether the water has come all the way to the root.</summary>
    internal bool HasArrived => Basin >= 1f;

    /// <summary>The tile the water runs into just now, or null while none fills.</summary>
    internal int? Front { get; private set; }

    /// <summary>The tile's water and place now.</summary>
    internal ChannelTileFlow this[int tile]
    {
        get
        {
            ref readonly var t = ref _tiles[tile];
            return new ChannelTileFlow(t.Fill, t.Level, t.Entry, OffsetOf(t));
        }
    }

    /// <summary>Whether water stands in the tile as far as its block shows it.</summary>
    internal bool IsWet(int tile) => _tiles[tile].Fill >= 0.5f;

    /// <summary>Whether water comes into the tile now.</summary>
    internal bool IsFed(int tile) => _fedFrom[tile] != Dry && !IsTurning(tile);

    /// <summary>Whether the tile has not come to rest yet.</summary>
    internal bool IsTurning(int tile) => _tiles[tile].Since < GardenConfig.ChannelTurnSeconds;

    /// <summary>Whether water that fills the tile runs out by a side of the grid (0..3) against stone: nothing there takes
    /// it.</summary>
    internal bool Leaks(int tile, int side)
    {
        if (!IsFed(tile) || _fedFrom[tile] == side || _tiles[tile].Fill < 1f || !_grid.Opens(tile, _turns[tile], side)) return false;
        if (side == ChannelGrid.Ahead && tile == _grid.LastTile) return false;
        if (side == ChannelGrid.Back && tile == _grid.SpringColumn) return false;
        return !_grid.TryNeighbor(tile, side, out var next) || IsTurning(next) || !_grid.Opens(next, _turns[next], side + ChannelGrid.Back);
    }

    /// <summary>Puts every tile at rest at <paramref name="turns"/> and the water where it ends up.</summary>
    internal void Settle(ReadOnlySpan<byte> turns)
    {
        turns.CopyTo(_turns);
        var wet = new bool[_tiles.Length];
        Basin = _grid.Flood(_turns, wet) ? 1f : 0f;
        for (var i = 0; i < _tiles.Length; i++)
            _tiles[i] = new Tile { Fill = wet[i] ? 1f : 0f, Level = wet[i] ? 1f : 0f, Since = GardenConfig.ChannelTurnSeconds };
        Feed();
        for (var i = 0; i < _tiles.Length; i++) _tiles[i].Entry = Math.Max(_fedFrom[i], 0);
        Front = null;
        _isStill = true;
    }

    /// <summary>Turns a tile by <paramref name="quarters"/>, clockwise from above; the water in it goes round with it.</summary>
    internal void Turn(int tile, int quarters)
    {
        ref var t = ref _tiles[tile];
        t.From = OffsetOf(t) - quarters;
        t.Since = 0f;
        t.Entry = (t.Entry + quarters) & (ChannelGrid.Sides - 1);
        _turns[tile] = (byte)((_turns[tile] + quarters) & (ChannelGrid.Sides - 1));
        _isStill = false;
    }

    /// <summary>Lets time pass.</summary>
    internal void Advance(float deltaTime)
    {
        HasRun = true;
        for (_spare += deltaTime; _spare >= StepSeconds; _spare -= StepSeconds)
        {
            if (_isStill)
            {
                _spare %= StepSeconds;
                return;
            }
            Step();
        }
    }

    // One step; the water is still once a whole one moved nothing
    private void Step()
    {
        var moved = false;
        foreach (ref var tile in _tiles.AsSpan())
        {
            if (tile.Since >= GardenConfig.ChannelTurnSeconds) continue;
            tile.Since += StepSeconds;
            moved = true;
        }
        Feed();
        Front = null;
        for (var i = 0; i < _tiles.Length; i++)
        {
            if (_fedFrom[i] == Dry) moved |= Drain(ref _tiles[i]);
            else if (Run(ref _tiles[i], _fedFrom[i]))
            {
                moved = true;
                if (_tiles[i].Fill < 1f) Front = i;
            }
        }
        moved |= RunBasin();
        _isStill = !moved;
    }

    // Finds the tiles water comes into: from the spring on, through every tile it has filled
    private void Feed()
    {
        Array.Fill(_fedFrom, Dry);
        Reach(_grid.SpringColumn, ChannelGrid.Back);
        while (_reached.TryDequeue(out var tile))
        {
            if (_tiles[tile].Fill < 1f) continue;
            for (var side = 0; side < ChannelGrid.Sides; side++)
                if (_grid.Opens(tile, _turns[tile], side) && _grid.TryNeighbor(tile, side, out var next))
                    Reach(next, (side + ChannelGrid.Back) & (ChannelGrid.Sides - 1));
        }
    }

    private void Reach(int tile, int from)
    {
        if (IsTurning(tile) || !_grid.Opens(tile, _turns[tile], from)) return;
        if (_fedFrom[tile] == Dry) _reached.Enqueue(tile);
        // Two ways may lead to a tile: one that fills goes on filling from where it began
        else if (from != _tiles[tile].Entry || _tiles[tile].Fill is <= 0f or >= 1f) return;
        _fedFrom[tile] = from;
    }

    private static bool Run(ref Tile tile, int from)
    {
        if (tile.Entry != from)
        {
            // Half full from another side: that water gives way to what comes in now
            if (tile.Fill < 1f) tile.Fill = 0f;
            tile.Entry = from;
        }
        if (tile is { Fill: >= 1f, Level: >= 1f }) return false;
        tile.Fill = MathF.Min(1f, tile.Fill + StepSeconds / GardenConfig.ChannelFillSeconds);
        tile.Level = MathF.Min(1f, MathF.Max(tile.Level, FirstLevel) + StepSeconds / GardenConfig.ChannelRiseSeconds);
        return true;
    }

    private static bool Drain(ref Tile tile)
    {
        if (tile.Level <= 0f) return false;
        tile.Level -= StepSeconds / GardenConfig.ChannelDrainSeconds;
        if (tile.Level <= 0f) (tile.Fill, tile.Level) = (0f, 0f);
        return true;
    }

    private bool RunBasin()
    {
        var last = _grid.LastTile;
        var isFed = _fedFrom[last] != Dry && _tiles[last].Fill >= 1f && _grid.Opens(last, _turns[last], ChannelGrid.Ahead);
        var before = Basin;
        Basin = MathUtils.Clamp01(Basin + (isFed ? StepSeconds / GardenConfig.BasinFillSeconds : -StepSeconds / GardenConfig.ChannelDrainSeconds));
        return Basin != before;
    }

    // Eases from where it lay to its turn, the part of a step still to come included so that it moves every frame
    private float OffsetOf(in Tile tile) =>
        tile.Since >= GardenConfig.ChannelTurnSeconds
            ? 0f
            : tile.From * (1f - MathUtils.SmoothStep((tile.Since + _spare) / GardenConfig.ChannelTurnSeconds));
}
