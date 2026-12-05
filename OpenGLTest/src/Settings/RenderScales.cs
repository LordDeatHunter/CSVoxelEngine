using System;

namespace VoxelEngine.Settings;

/// <summary>
/// The Render Scale option's levels (<see cref="GraphicsOptions.RenderScale"/>): the share of the window's width and
/// height the world is rendered at before the upscale pass stretches it back over the window (the HUD is always drawn
/// at the window's own size). Index 0 is Auto, which lowers the scale while the GPU misses its frame budget and raises
/// it again once there is headroom (<c>Rendering.AutoRenderScale</c>); the rest are fixed scales, 100% last. GL-free.
/// </summary>
public static class RenderScales
{
    /// <summary>The Auto level: the scale follows the GPU's frame time.</summary>
    public const int Auto = 0;

    /// <summary>The fixed scales after Auto, ascending; the last is the full window.</summary>
    private static readonly float[] Fixed = [0.5f, 0.6f, 0.7f, 0.8f, 0.9f, 1f];

    /// <summary>The 100% level, the factory one.</summary>
    public static int Full => Fixed.Length;

    /// <summary>The settings row's labels, indexed by level.</summary>
    public static readonly string[] Names = ["Auto", "50%", "60%", "70%", "80%", "90%", "100%"];

    /// <summary>The lowest scale any level or Auto renders at.</summary>
    public static float Min => Fixed[0];

    /// <summary>The fixed scale of <paramref name="level"/>, or null for Auto; an out-of-range level clamps.</summary>
    public static float? FixedScale(int level) =>
        level == Auto ? null : Fixed[Math.Clamp(level, 1, Fixed.Length) - 1];

    /// <summary>The render size along one axis for a window <paramref name="output"/> pixels long: never under 2 and
    /// exactly <paramref name="output"/> at a scale of 1, so 100% renders the window's own pixels.</summary>
    public static int RenderLength(int output, float scale) =>
        scale >= 1f ? Math.Max(2, output) : Math.Max(2, (int)MathF.Round(output * scale));
}
