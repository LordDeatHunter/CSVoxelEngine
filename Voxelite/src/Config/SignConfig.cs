namespace VoxelEngine.Config;

/// <summary>What a sign holds and how its writing is drawn (<see cref="Simulation.Signs.SignManager"/>).</summary>
public static class SignConfig
{
    /// <summary>Lines of writing on one sign, and the most characters in each.</summary>
    public const int Lines = 4;
    public const int MaxLineLength = 16;

    /// <summary>The most written signs one world keeps, saves and sends.</summary>
    public const int MaxSigns = 4096;

    /// <summary>Blocks from the eye at which the writing is gone, the stretch it fades over, and the most signs drawn at
    /// once (the nearest win).</summary>
    public const float TextRangeBlocks = 32f;
    public const float TextFadeBlocks = 8f;
    public const int DrawnSigns = 64;

    /// <summary>Height of a capital and the step from line to line, in blocks; a line too wide for
    /// <see cref="TextWidth"/> is drawn smaller.</summary>
    public const float CapHeight = 0.085f;
    public const float LinePitch = 0.125f;
    public const float TextWidth = 0.9f;

    /// <summary>How far the writing floats off the board, so the two never fight over a pixel.</summary>
    public const float TextLift = 0.006f;
}
