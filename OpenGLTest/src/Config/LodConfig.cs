namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the far LOD built from the world's real blocks (plans/LOD.md): how a group of blocks becomes one cell,
/// how far down and up a column is scanned, and the background scanner's pacing.
/// </summary>
public static class LodConfig
{
    /// <summary>
    /// A 2-block cell is solid when at least this many of its 8 blocks are. Two keeps a 1-block trunk, wall or floor
    /// (two of a cell's eight blocks), while a lone block disappears.
    /// </summary>
    public const int SolidMinOfEightBlocks = 2;

    /// <summary>
    /// A 4- or 8-block cell is solid when at least this many of its 8 child cells are. Higher than the block rule, since
    /// each step that rounds up would otherwise lift the coarse surface another step above the real one.
    /// </summary>
    public const int SolidMinOfEightCells = 3;

    /// <summary>How far under the lowest surface of a column's 3x3 neighborhood its scanned band starts, in blocks.</summary>
    public const int BandDepthBlocks = 16;

    /// <summary>
    /// How far above a column's highest surface the band reaches before the first all-air chunk ends it, in blocks:
    /// trees and most structures. A taller one keeps the band going, since only an all-air chunk ends it.
    /// </summary>
    public const int BandHeadroomBlocks = 48;

    /// <summary>The shortest run of fraying water that is drawn from afar as a fall, in blocks.</summary>
    public const int LeastFallBlocks = 8;

    /// <summary>How long the scanner waits when there is nothing to scan, in milliseconds.</summary>
    public const int ScannerIdleMs = 250;

    /// <summary>How often the scanner writes its changed columns to disk, in seconds.</summary>
    public const double ScannerSaveIntervalSeconds = 10;

    /// <summary>The side of one on-disk group of column records, in chunk columns.</summary>
    public const int GroupColumns = 32;

    /// <summary>
    /// No far LOD draws within this many chunks of the camera's, up and down too, whatever has loaded: right next to the
    /// player only the real chunks ever show, at spawn and after a teleport too.
    /// </summary>
    public const int NearHideChunks = 6;

    /// <summary>
    /// How far inside the reach of the real chunks a region that draws nothing must lie, in chunks, for its rebuild to
    /// wait until it may show (<c>LodRebuildHold</c>): the distance the player walks while it is rebuilt.
    /// </summary>
    public const int RebuildHoldMarginChunks = 2;

    /// <summary>A loaded region that keeps changing (water running through a cave) is rebuilt at most this often, in
    /// seconds.</summary>
    public const double RebuildIntervalSeconds = 2;

    /// <summary>
    /// The outermost ring stands in for a finer one that is not built yet, but never this near the camera, in blocks: where
    /// the 8-block cells begin, so its chunk-sized blocks are one step too coarse there and never two.
    /// </summary>
    public const int DistantNearBlocks = 1024;

    /// <summary>The most threads that make the outermost ring's tiles.</summary>
    public const int DistantThreads = 4;

    /// <summary>How often columns recorded again are read into their far tile, in seconds: every such tile is one region
    /// rebuilt, and sent again to the clients that hold it.</summary>
    public const double DistantRefreshSeconds = 30;

    /// <summary>
    /// The sun a far-LOD face gets when a solid cell stands over the open cell in front of it (a cliff under an
    /// overhang, a wall under a canopy); a face with open sky above gets full sun. Coarse on purpose: the cells are
    /// 2 to 8 blocks, so this stands in for the sky light a chunk would have propagated.
    /// </summary>
    public const float CoveredSkyExposure = 0.35f;
}
