namespace VoxelEngine.Settings;

/// <summary>
/// The Shadow Quality option's levels (<see cref="GraphicsOptions.ShadowQuality"/>), cheapest first. They only change
/// the far shadow cascade, the one past the near box: High re-renders its cached map as soon as the sun has turned half
/// a far texel (the factory look); Medium lets it lag the sun a little more and age longer, for far fewer re-renders;
/// Low draws no far cascade, so shadows end with the near box. The near cascade is the same at every level.
/// </summary>
public static class ShadowQualities
{
    public const int Low = 0;
    public const int Medium = 1;
    public const int High = 2;

    /// <summary>The settings row's labels, indexed by level.</summary>
    public static readonly string[] Names = ["Low", "Medium", "High"];
}
