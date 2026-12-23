namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the loading screen's picture and of the break that ends it (<see cref="VoxelEngine.UI.Menus.LoadingMosaic"/>):
/// the picture divides into tiles, their seams light up, and the tiles come loose in a wave from the middle outward.
/// Shares are parts of the whole break, 0..1.
/// </summary>
public static class LoadingMosaicConfig
{
    /// <summary>Seconds the whole break takes, from the intact picture to the last tile gone.</summary>
    public const float BreakSeconds = 0.9f;

    /// <summary>The longest frame the break counts in full, so one hitch right after loading never swallows it.</summary>
    public const float MaxStepSeconds = 0.05f;

    /// <summary>Width of a tile in canvas units; the grid is as many whole tiles as cover the canvas.</summary>
    public const float TileSize = 80f;

    /// <summary>How far a tile's corner may sit from its place on the even grid, as a share of a tile (under a
    /// half, so no tile turns inside out): the slightly uneven pieces.</summary>
    public const float CornerJitter = 0.22f;

    /// <summary>The opening crack: the first tile comes loose this far into the break, its seams lighting up before.</summary>
    public const float CrackShare = 0.09f;

    /// <summary>How long the wave takes to reach the farthest tile after the first one let go.</summary>
    public const float WaveShare = 0.5f;

    /// <summary>How much of the wave's order is each tile's own chance rather than its distance from the middle.</summary>
    public const float WaveJitter = 0.25f;

    /// <summary>How far ahead of the tiles the crack runs: a tile's seams start to light at this share of the time it
    /// comes loose at, so the crack has crossed the picture while most of it still holds.</summary>
    public const float SeamLead = 0.45f;

    /// <summary>How long a tile's seams keep glowing after it came loose.</summary>
    public const float SeamFadeShare = 0.16f;

    /// <summary>The loading card is gone this far into the break.</summary>
    public const float CardShare = 0.12f;

    /// <summary>Canvas units a loose tile drifts away from the middle of the picture.</summary>
    public const float DriftDistance = 170f;

    /// <summary>Canvas units a loose tile falls by the time it is gone.</summary>
    public const float FallDistance = 520f;

    /// <summary>Radians a tile turns in the picture's plane, at most, either way.</summary>
    public const float MaxSpin = 1.1f;

    /// <summary>Radians a tile tumbles out of the picture's plane: at least, and at most.</summary>
    public const float MinTumble = 1.6f;
    public const float MaxTumble = 3.6f;

    /// <summary>A loose tile keeps its full size for this share of its flight, then shrinks to nothing.</summary>
    public const float ShrinkAfter = 0.4f;

    /// <summary>The snapshot's width in pixels as a world keeps it (<c>backdrop.png</c>): sharp enough for the loading
    /// screen and its tiles; the main menu softens it when it loads it.</summary>
    public const int SnapshotWidth = 960;

    /// <summary>The width the main menu shrinks a snapshot to before blurring it; a snapshot no wider than this is an
    /// older, already softened one and is shown as it is.</summary>
    public const int MenuWidth = 480;

    /// <summary>Box-blur radius of the main menu's picture, in its own pixels.</summary>
    public const int MenuBlurRadius = 3;

    /// <summary>Box-blur radius of the loading screen's picture, in its own pixels: a little, so the text stays easy to read.</summary>
    public const int LoadingBlurRadius = 3;
}
