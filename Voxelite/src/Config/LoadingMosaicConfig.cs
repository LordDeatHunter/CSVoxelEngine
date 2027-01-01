namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the loading screen's picture and of the reveal that ends it (<see cref="VoxelEngine.UI.Menus.LoadingMosaic"/>):
/// the picture is a mosaic of small even tiles that vanish in place, batch after batch, scattered over the whole
/// screen. Shares are parts of the whole reveal, 0..1.
/// </summary>
public static class LoadingMosaicConfig
{
    /// <summary>Seconds the whole reveal takes, from the whole picture to the last tile gone.</summary>
    public const float RevealSeconds = 0.9f;

    /// <summary>The longest frame the reveal counts in full, so one hitch right after loading never swallows it.</summary>
    public const float MaxStepSeconds = 0.05f;

    /// <summary>Width of a tile in canvas units; the grid is as many whole tiles as cover the canvas.</summary>
    public const float TileSize = 60f;

    /// <summary>The loading card is gone this far into the reveal, and the first batch of tiles starts to go.</summary>
    public const float CardShare = 0.1f;

    /// <summary>How long one tile takes to vanish.</summary>
    public const float TileShare = 0.17f;

    /// <summary>How far a tile may start after its batch does: a small offset of its own, so a batch blinks out as a
    /// ripple of tiles and not as one frame.</summary>
    public const float TileOffsetShare = 0.07f;

    /// <summary>How bright a tile flashes as it starts to go, added to its picture.</summary>
    public const float TileFlash = 0.16f;

    /// <summary>The snapshot's width in pixels as a world keeps it (<c>backdrop.png</c>): sharp enough for the main
    /// menu, the loading screen and its tiles.</summary>
    public const int SnapshotWidth = 960;

    /// <summary>A snapshot no wider than this is an older one, saved small and already softened.</summary>
    public const int SoftenedWidth = 480;

    /// <summary>The width a snapshot is shrunk to for its world's row in the menu: twice the row's picture, for large GUI
    /// scales.</summary>
    public const int RowPictureWidth = 224;

    /// <summary>Box-blur radius of the loading screen's picture, in its own pixels: a little, so the text stays easy to read.</summary>
    public const int LoadingBlurRadius = 3;

    /// <summary>
    /// The share of the tiles each batch takes, in the order the batches go: a few at first, most in the middle, a
    /// few last ones. They add up to 1.
    /// </summary>
    public static readonly float[] BatchShares = [0.04f, 0.1f, 0.19f, 0.25f, 0.21f, 0.14f, 0.07f];
}
