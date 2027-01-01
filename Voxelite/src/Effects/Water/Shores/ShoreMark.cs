using System.Numerics;

namespace VoxelEngine.Effects.Water.Shores;

/// <summary>
/// What a wave leaves on the ground it ran over (<c>flow.waves.mark</c>; <c>ShoreDamp</c> in test-fragment.glsl). It is gone after
/// <paramref name="DryFastest"/>..<paramref name="DrySlowest"/> of the time from wave to wave, and stays <paramref name="Edge"/>
/// (0..1) strong within <paramref name="EdgeBlocks"/> of the edge. A fresh one multiplies the ground's color by
/// <paramref name="Darken"/>, makes it <paramref name="Richness"/> richer, and mirrors the sky by <paramref name="Sheen"/>, with
/// the colors of a thin film by <paramref name="Film"/>. It glows in <paramref name="Glow"/> (linear light, 0 not at all),
/// redder as it cools, over the first <paramref name="GlowShare"/> of its fading.
/// </summary>
public sealed record ShoreMark(float DryFastest, float DrySlowest, float Edge, float EdgeBlocks, float Darken, float Richness,
    float Sheen, float Film, Vector3 Glow, float GlowShare)
{
    /// <summary>Damp ground, as water leaves it.</summary>
    public static ShoreMark Damp { get; } = new(ShoreConfig.DryFastest, ShoreConfig.DrySlowest, ShoreConfig.EdgeDamp,
        ShoreConfig.EdgeDampBlocks, ShoreConfig.DampDarken, ShoreConfig.DampRichness, ShoreConfig.DampSheen, 0f, Vector3.Zero, 0f);
}
