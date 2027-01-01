using System;
using System.Collections.Generic;

namespace VoxelEngine.UI.Menus;

/// <summary>
/// Which tile of a grid goes when in the loading screen's reveal, GL-free. The batches take their shares of the
/// tiles (<see cref="LoadingMosaicConfig.BatchShares"/>) side by side, a tile at a time, each time the tile that lies
/// farthest from the taking batch's own tiles so far among a few hashed candidates (measured around the picture's
/// edges), so every batch is scattered over the whole screen without clumps, rows or a checkerboard, and none is left
/// with only the others' leftovers. Inside its batch a tile starts a small
/// hashed moment late. The same grid always gives the same pattern.
/// </summary>
public sealed class MosaicPattern
{
    // How many tiles are tried for each place in the order: enough to keep them apart, few enough to stay irregular
    private const int Candidates = 16;

    // The flash is at its brightest and over this far into a tile's going
    private const float FlashPeak = 0.15f;
    private const float FlashEnd = 0.5f;

    private readonly byte[] _batch;
    private readonly float[] _startAt;

    public MosaicGrid Grid { get; }

    public MosaicPattern(MosaicGrid grid)
    {
        Grid = grid;
        _batch = new byte[grid.Count];
        _startAt = new float[grid.Count];

        var free = new List<int>(grid.Count);
        for (var tile = 0; tile < grid.Count; tile++)
            free.Add(tile);
        // Per batch, each tile's distance to the batch's nearest tile so far
        var nearest = new float[LoadingMosaic.BatchCount][];
        for (var batch = 0; batch < nearest.Length; batch++)
        {
            nearest[batch] = new float[grid.Count];
            Array.Fill(nearest[batch], float.MaxValue);
        }

        var taken = new int[LoadingMosaic.BatchCount];
        var draw = 0u;
        for (var placed = 1; placed <= grid.Count; placed++)
        {
            var batch = FurthestBehind(taken, placed);
            taken[batch]++;
            var tile = TakeFarthest(grid, free, nearest[batch], ref draw);
            _batch[tile] = (byte)batch;
            _startAt[tile] = LoadingMosaic.BatchStart(batch) + Chance((uint)tile) * LoadingMosaicConfig.TileOffsetShare;
        }
    }

    // The batch that has the fewest tiles for its share of the ones placed so far
    private static int FurthestBehind(int[] taken, int placed)
    {
        var behind = 0;
        var most = float.MinValue;
        for (var batch = 0; batch < taken.Length; batch++)
        {
            var owed = LoadingMosaicConfig.BatchShares[batch] * placed - taken[batch];
            if (owed <= most) continue;
            most = owed;
            behind = batch;
        }
        return behind;
    }

    /// <summary>The batch the tile goes with, 0 the first.</summary>
    public int BatchOf(int column, int row) => _batch[row * Grid.Columns + column];

    /// <summary>When the tile starts to go, as progress: its batch's start plus its own small offset.</summary>
    public float StartAt(int column, int row) => _startAt[row * Grid.Columns + column];

    /// <summary>The tile's state at <paramref name="progress"/>: whole until its start, then shrinking to its center
    /// with a soft ease, flashing briefly as it starts, and gone <see cref="LoadingMosaicConfig.TileShare"/> later.</summary>
    public MosaicPiece Piece(int column, int row, float progress)
    {
        var t = MathUtils.Clamp01(progress);
        var going = t >= 1f ? 1f : MathUtils.Clamp01((t - StartAt(column, row)) / LoadingMosaicConfig.TileShare);
        if (going <= 0f)
            return new MosaicPiece(1f, 0f);
        return new MosaicPiece(1f - MathUtils.SmoothStep(going), MathUtils.SmoothStep(0f, FlashPeak, going) * (1f - MathUtils.SmoothStep(FlashPeak, FlashEnd, going)));
    }

    // Takes one free tile for the running batch: of a few hashed candidates the one farthest from the batch's tiles so
    // far (nearest holds each free tile's distance to them)
    private static int TakeFarthest(MosaicGrid grid, List<int> free, float[] nearest, ref uint draw)
    {
        var best = 0;
        for (var i = 0; i < Candidates; i++)
        {
            var candidate = (int)(Chance(draw++ ^ 0x9E3779B9u) * free.Count);
            if (i == 0 || nearest[free[candidate]] > nearest[free[best]])
                best = candidate;
        }

        var tile = free[best];
        free[best] = free[^1];
        free.RemoveAt(free.Count - 1);
        for (var other = 0; other < nearest.Length; other++)
            nearest[other] = MathF.Min(nearest[other], DistanceSquared(grid, tile, other));
        return tile;
    }

    // Between two tiles' places, the short way around the picture's edges, so the edges are spread like the middle
    private static float DistanceSquared(MosaicGrid grid, int a, int b)
    {
        var dx = Math.Abs(a % grid.Columns - b % grid.Columns);
        var dy = Math.Abs(a / grid.Columns - b / grid.Columns);
        dx = Math.Min(dx, grid.Columns - dx);
        dy = Math.Min(dy, grid.Rows - dy);
        return dx * dx + dy * dy;
    }

    // A fixed chance in [0, 1) per number, so a grid's pattern is the same every time it is built
    private static float Chance(uint number)
    {
        unchecked
        {
            var h = number * 374761393u + 2246822519u;
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / 16777216f;
        }
    }
}
