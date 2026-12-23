using System;
using System.Numerics;

namespace VoxelEngine.Effects.Surfaces;

/// <summary>
/// GL-free twin of the lava glow in test-fragment.glsl's lava branch: lava is not shown as its tile is
/// stored. A texel that is redder than it is green or blue counts as molten and is doubled over an orange
/// floor; a neutral one (crust) keeps its own color. The lava tile is therefore painted in the colors this
/// turns into the wanted ones (<c>tools/generate-lava-texture.py</c> solves <see cref="Shown"/> backwards),
/// and whatever shows lava without the shader (the map) passes its tile color through here.
/// </summary>
public static class LavaGlow
{
    /// <summary>The orange a fully molten texel is lifted by, in display (sRGB) space: the shader's literal.</summary>
    public static readonly Vector3 Floor = new(0.55f, 0.13f, 0.01f);

    /// <summary>How much the red channel's lead over green and blue is scaled into <see cref="Molten"/>.</summary>
    public const float MoltenGain = 4f;

    /// <summary>The middle of the shader's fast shimmer, which swings the glow between 0.8 and 1.</summary>
    public const float MeanShimmer = 0.9f;

    /// <summary>How molten a display-space texel is, 0 (crust, kept as stored) to 1 (fully glowing).</summary>
    public static float Molten(Vector3 albedoSrgb) =>
        Math.Clamp((albedoSrgb.X - MathF.Max(albedoSrgb.Y, albedoSrgb.Z)) * MoltenGain, 0f, 1f);

    /// <summary>The display-space color the shader shows for a display-space lava texel at shimmer
    /// <paramref name="shimmer"/>, clipped to 1 as the shader clips it.</summary>
    public static Vector3 Shown(Vector3 albedoSrgb, float shimmer)
    {
        var glowing = Vector3.Lerp(albedoSrgb, albedoSrgb * 2f + Floor, Molten(albedoSrgb));
        return Vector3.Min(glowing * shimmer, Vector3.One);
    }

    /// <summary><see cref="Shown"/> at the middle of the shimmer for a linear color, linear again: what a lava
    /// tile's mean color looks like in the world.</summary>
    public static Vector3 ShownLinear(Vector3 albedoLinear)
    {
        var srgb = new Vector3(ColorSpace.LinearToSrgb(albedoLinear.X), ColorSpace.LinearToSrgb(albedoLinear.Y),
            ColorSpace.LinearToSrgb(albedoLinear.Z));
        return ColorSpace.SrgbToLinear(Shown(srgb, MeanShimmer));
    }
}
