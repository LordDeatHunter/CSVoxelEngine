namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the HUD's liquid bars (mana, stamina): the look <c>LiquidBar</c> packs into the <c>uLiquid*</c>
/// uniforms of ui-fragment.glsl. Sizes are in canvas units unless a name says otherwise.
/// </summary>
public static class LiquidBarConfig
{
    /// <summary>The art pixel the whole bar is drawn in, the bevel's, so the flow moves in the UI's grain.</summary>
    public const float PixelSize = UI.Bevel.PixelSize;

    /// <summary>Opacity of the whole bar.</summary>
    public const float Opacity = 0.94f;

    /// <summary>Height of a flow noise cell; a cell is three times as long, so the flow reads as streaks.</summary>
    public const float NoiseCellSize = 4f;

    /// <summary>
    /// Cells the flow noise repeats after along the bar (ui-fragment.glsl's <c>LiquidPeriod</c>): the scroll
    /// offsets wrap here, so they stay small however long the game has run.
    /// </summary>
    public const float NoisePeriodCells = 64f;

    /// <summary>How fast the broad and the fine noise layer drift toward the fill edge, in cells per second.</summary>
    public const float SlowFlowCellsPerSecond = 0.45f;
    public const float FastFlowCellsPerSecond = 1.7f;

    /// <summary>How far the noise swings the fill between its deep and its bright color.</summary>
    public const float NoiseContrast = 0.95f;

    /// <summary>White added along the gloss line near the top of the fill.</summary>
    public const float GlossStrength = 0.2f;

    /// <summary>Distance over which the white-hot fill edge falls to 1/e, into the fill and onto the track.</summary>
    public const float EdgeGlowReach = 5f;

    /// <summary>
    /// The edge (its glow and its ripple) fades in over this share of the bar next to either end, so a full bar
    /// and an empty one show none.
    /// </summary>
    public const float EdgeFadeShare = 0.03f;

    /// <summary>Cycles per second of the edge ripple and the mote twinkle.</summary>
    public const float PhaseHz = 0.7f;

    /// <summary>Art pixels per second the motes are carried along, and the columns their pattern repeats after
    /// (ui-fragment.glsl's <c>LiquidMotePeriod</c>).</summary>
    public const float MoteDriftPixelsPerSecond = 9f;
    public const float MotePeriodPixels = 256f;

    /// <summary>Share of the fill's art pixels that hold a mote, and the white a mote adds at its brightest.</summary>
    public const float MoteDensity = 0.06f;
    public const float MoteStrength = 0.55f;

    /// <summary>Per-second rate the pale drain ghost closes on the fill after a spend (MathUtils.Damp).</summary>
    public const float GhostDampRate = 6f;
}
