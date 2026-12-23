using System;
using System.Numerics;

namespace VoxelEngine.UI.Menus;

/// <summary>
/// The break that ends the loading screen, GL-free: the picture divides into slightly uneven tiles, their seams light
/// up as a crack running out from the middle, and each tile comes loose in that wave, drifts outward, tumbles, falls
/// and shrinks to nothing. A pure function of the grid, the tile and the break's progress (0 the intact picture, 1
/// every tile gone), which <see cref="LoadingScreenView"/> advances; the renderer only draws what this says.
/// </summary>
public static class LoadingMosaic
{
    /// <summary>The share of the break one tile takes from coming loose to being gone.</summary>
    public const float FlightShare = 1f - LoadingMosaicConfig.CrackShare - LoadingMosaicConfig.WaveShare;

    /// <summary>The grid for a canvas: near-square tiles about <see cref="LoadingMosaicConfig.TileSize"/> wide.</summary>
    public static MosaicGrid GridFor(Vector2 canvas)
    {
        var columns = Math.Max(1, (int)MathF.Round(canvas.X / LoadingMosaicConfig.TileSize));
        var rows = Math.Max(1, (int)MathF.Round(canvas.Y * columns / MathF.Max(1f, canvas.X)));
        return new MosaicGrid(columns, rows);
    }

    /// <summary>
    /// Where the grid's corner (<paramref name="column"/>, <paramref name="row"/>) sits in the picture, 0..1 each way
    /// with Y down. A corner is shared by the tiles around it, so the tiles cover the picture without a gap or an
    /// overlap; one inside the picture is nudged off the even grid, one on the picture's border only along it.
    /// </summary>
    public static Vector2 Corner(MosaicGrid grid, int column, int row)
    {
        var x = column / (float)grid.Columns;
        var y = row / (float)grid.Rows;
        var innerColumn = column > 0 && column < grid.Columns;
        var innerRow = row > 0 && row < grid.Rows;
        if (innerColumn)
            x += (Chance(column, row, 1) * 2f - 1f) * LoadingMosaicConfig.CornerJitter / grid.Columns;
        if (innerRow)
            y += (Chance(column, row, 2) * 2f - 1f) * LoadingMosaicConfig.CornerJitter / grid.Rows;
        return new Vector2(x, y);
    }

    /// <summary>
    /// When the tile comes loose, as progress: the middle of the picture first, at
    /// <see cref="LoadingMosaicConfig.CrackShare"/>, and the corners last, each tile a little early or late by chance.
    /// </summary>
    public static float ReleaseAt(MosaicGrid grid, int column, int row)
    {
        var fromMiddle = FromMiddle(grid, column, row).Length() / MathF.Sqrt(2f);
        var order = fromMiddle * (1f - LoadingMosaicConfig.WaveJitter) + Chance(column, row, 3) * LoadingMosaicConfig.WaveJitter;
        return LoadingMosaicConfig.CrackShare + LoadingMosaicConfig.WaveShare * MathUtils.Clamp01(order);
    }

    /// <summary>Opacity of the loading card (title, spinner, bar) over the break: it is gone before the tiles are.</summary>
    public static float CardAlpha(float progress) =>
        1f - MathUtils.SmoothStep(MathUtils.Clamp01(progress) / LoadingMosaicConfig.CardShare);

    /// <summary>The tile's state at <paramref name="progress"/> on a <paramref name="canvas"/>-sized picture.</summary>
    public static MosaicPiece Piece(MosaicGrid grid, int column, int row, Vector2 canvas, float progress)
    {
        var t = MathUtils.Clamp01(progress);
        var release = ReleaseAt(grid, column, row);
        var flight = t >= 1f ? 1f : MathUtils.Clamp01((t - release) / FlightShare);

        // The crack runs ahead of the wave: the seams light up early and die down once the tile is on its way
        var lit = release * LoadingMosaicConfig.SeamLead;
        var seam = MathUtils.SmoothStep(lit, lit + LoadingMosaicConfig.CrackShare, t)
                   * (1f - MathUtils.SmoothStep(release, release + LoadingMosaicConfig.SeamFadeShare, t));
        if (flight <= 0f)
            return new MosaicPiece(Vector2.Zero, 1f, 0f, 0f, 0f, seam, seam);

        // Away from the middle, a little to one side by chance; a jump at first that eases out, then the fall takes over
        var away = FromMiddle(grid, column, row) * canvas;
        var heading = (away.LengthSquared() > 1e-6f ? MathF.Atan2(away.Y, away.X) : -MathF.PI * 0.5f)
                      + (Chance(column, row, 4) - 0.5f) * 1.2f;
        var offset = new Vector2(MathF.Cos(heading), MathF.Sin(heading))
                     * (LoadingMosaicConfig.DriftDistance * MathUtils.EaseOutCubic(flight))
                     + new Vector2(0f, LoadingMosaicConfig.FallDistance * flight * flight);

        var spin = (Chance(column, row, 5) * 2f - 1f) * LoadingMosaicConfig.MaxSpin * flight;
        var tumble = MathUtils.LerpUnclamped(LoadingMosaicConfig.MinTumble, LoadingMosaicConfig.MaxTumble, Chance(column, row, 6))
                     * flight;
        var axis = Chance(column, row, 7) * MathF.PI;
        var scale = 1f - MathUtils.SmoothStep(LoadingMosaicConfig.ShrinkAfter, 1f, flight);
        return new MosaicPiece(offset, scale, spin, tumble, axis, seam, MathF.Max(seam, MathUtils.SmoothStep(0f, 0.2f, flight)));
    }

    // The tile's middle from the picture's, -1..1 each way
    private static Vector2 FromMiddle(MosaicGrid grid, int column, int row) =>
        new((column + 0.5f) / grid.Columns * 2f - 1f, (row + 0.5f) / grid.Rows * 2f - 1f);

    // A fixed chance in [0, 1) per tile or corner and purpose, so a break looks the same every frame it is drawn
    private static float Chance(int column, int row, int purpose)
    {
        unchecked
        {
            var h = (uint)column * 374761393u + (uint)row * 668265263u + (uint)purpose * 2246822519u;
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / 16777216f;
        }
    }
}
