using System;
using System.Numerics;

namespace VoxelEngine.Effects.Post;

/// <summary>
/// The C# twin of <c>post-fragment.glsl</c>'s tonemap and display grade, used only by tests: exposure, then a
/// per-channel clamp to 0..1, exactly what the pre-HDR 8-bit target did to an over-bright
/// channel. A hue-preserving shoulder kept sunlit snow cream, sand orange and lava red instead
/// of letting them clip toward white and yellow, so it was dropped. <see cref="Grade"/> is the
/// contrast and vibrance the pass lays over the finished display image.
/// </summary>
public static class Tonemap
{
    // Rec. 601 luma, the weights the post pass's Luma (FXAA) uses too
    private static readonly Vector3 LumaWeights = new(0.299f, 0.587f, 0.114f);

    /// <summary>Scale by <paramref name="exposure"/>, then clamp each channel to 0..1.</summary>
    public static Vector3 Apply(Vector3 hdr, float exposure) =>
        Vector3.Clamp(hdr * exposure, Vector3.Zero, Vector3.One);

    /// <summary>
    /// The display grade (<c>Grade</c> in post-fragment.glsl) of the display color <paramref name="c"/> (0..1):
    /// first a contrast S-curve of strength <paramref name="contrast"/> on the luma, added to every channel alike so
    /// a gray stays gray; then the vibrance, which pushes each channel away from the luma by up to
    /// <paramref name="vibrance"/>, scaled down by the color's chroma (max - min, so muted colors gain most and a fully
    /// saturated one nothing) and faded out over lumas from <paramref name="whiteStart"/> to 1, so near-whites still
    /// clip clean. Clamped to 0..1. Both strengths at 0 leave the color as it is.
    /// </summary>
    public static Vector3 Grade(Vector3 c, float contrast, float vibrance, float whiteStart)
    {
        var luma = Vector3.Dot(c, LumaWeights);
        var curved = MathUtils.Lerp(luma, luma * luma * (3f - 2f * luma), contrast);
        c = Vector3.Clamp(c + new Vector3(curved - luma), Vector3.Zero, Vector3.One);

        luma = Vector3.Dot(c, LumaWeights);
        var chroma = MathF.Max(c.X, MathF.Max(c.Y, c.Z)) - MathF.Min(c.X, MathF.Min(c.Y, c.Z));
        var boost = vibrance * (1f - chroma) * (1f - MathUtils.SmoothStep(whiteStart, 1f, luma));
        return Vector3.Clamp(new Vector3(luma) + (c - new Vector3(luma)) * (1f + boost), Vector3.Zero, Vector3.One);
    }
}
