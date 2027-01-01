using System;
using System.Numerics;

namespace VoxelEngine.UI.Menus;

/// <summary>
/// The reveal that ends the loading screen, GL-free: the picture is a mosaic of small even tiles, and the tiles vanish
/// in place, batch after batch, each batch scattered over the whole screen (<see cref="MosaicPattern"/>), so the game
/// shows through holes everywhere at once. This holds what does not depend on the pattern: the grid for a canvas, the
/// card's fade and when each batch starts. Progress runs from 0 (the whole picture) to 1 (every tile gone);
/// <see cref="LoadingScreenView"/> advances it and the renderer only draws what this says.
/// </summary>
public static class LoadingMosaic
{
    /// <summary>How many batches the tiles go in.</summary>
    public static int BatchCount => LoadingMosaicConfig.BatchShares.Length;

    /// <summary>The grid for a canvas: near-square tiles about <see cref="LoadingMosaicConfig.TileSize"/> wide.</summary>
    public static MosaicGrid GridFor(Vector2 canvas)
    {
        var columns = Math.Max(1, (int)MathF.Round(canvas.X / LoadingMosaicConfig.TileSize));
        var rows = Math.Max(1, (int)MathF.Round(canvas.Y * columns / MathF.Max(1f, canvas.X)));
        return new MosaicGrid(columns, rows);
    }

    /// <summary>Opacity of the loading card (title, spinner, bar) over the reveal: it is gone before the first tile goes.</summary>
    public static float CardAlpha(float progress) =>
        1f - MathUtils.SmoothStep(MathUtils.Clamp01(progress) / LoadingMosaicConfig.CardShare);

    /// <summary>
    /// When batch <paramref name="batch"/> starts, as progress: the first as the card is gone, the last just early
    /// enough for its latest tile to be gone at the end, the others evenly between. A batch takes longer than the
    /// step to the next one, so the batches overlap.
    /// </summary>
    public static float BatchStart(int batch)
    {
        const float last = 1f - LoadingMosaicConfig.TileShare - LoadingMosaicConfig.TileOffsetShare;
        var along = BatchCount > 1 ? batch / (float)(BatchCount - 1) : 0f;
        return MathUtils.LerpUnclamped(LoadingMosaicConfig.CardShare, last, along);
    }
}
