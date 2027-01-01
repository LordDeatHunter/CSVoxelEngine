using System.Numerics;

namespace VoxelEngine.Config;

/// <summary>Tuning of the night_vision ability (the night vision visor): the light it lifts the dark to
/// (<c>Effects.Lighting.NightVision</c>) and the screen's look behind it (post-fragment.glsl's <c>NightView</c>).</summary>
public static class NightVisionConfig
{
    /// <summary>The sRGB light everything shows at least in: bright enough to read a cave by, well under a torch's or the
    /// day's, a little green.</summary>
    public static readonly Vector3 Light = new(0.6f, 0.72f, 0.57f);

    /// <summary>Seconds night vision takes to come and to go, the screen's sweep included.</summary>
    public const float FadeSeconds = 0.45f;

    // --- The screen, in display colors ---

    /// <summary>The green ramp an image's brightness is shown in: black, half gray and white.</summary>
    public static readonly Vector3 Dark = new(0.014f, 0.05f, 0.026f), Middle = new(0.17f, 0.5f, 0.22f), Pale = new(0.76f, 0.94f, 0.7f);

    /// <summary>The power a brightness is raised to before the ramp: under 1 lifts the dark half.</summary>
    public const float Lift = 0.64f;

    /// <summary>The share of the real color that stays, so ores and blood can be told apart.</summary>
    public const float ColorShare = 0.32f;

    /// <summary>How much the corners of the view darken.</summary>
    public const float EdgeShade = 0.42f;

    /// <summary>How much darker the dark half of a scan line is, and how many lines cross a screen's height.</summary>
    public const float LineShade = 0.06f, Lines = 270f;

    /// <summary>The grain's most push up or down, how many of its spots cross a screen's height and how often a second they
    /// change into others.</summary>
    public const float Grain = 0.02f, GrainSpots = 360f, GrainRate = 7f;

    /// <summary>How much brighter the view is halfway through its switch-on.</summary>
    public const float Flash = 0.3f;

    /// <summary>How much stronger what glows blooms, as a share of the Bloom setting.</summary>
    public const float BloomGain = 0.5f;
}
