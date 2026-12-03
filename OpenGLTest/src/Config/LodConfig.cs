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

    /// <summary>How long the scanner waits when there is nothing to scan, in milliseconds.</summary>
    public const int ScannerIdleMs = 250;

    /// <summary>How often the scanner writes its changed columns to disk, in seconds.</summary>
    public const double ScannerSaveIntervalSeconds = 10;

    /// <summary>The side of one on-disk group of column records, in chunk columns.</summary>
    public const int GroupColumns = 32;
}
