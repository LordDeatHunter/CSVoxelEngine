using System;
using System.Numerics;
using VoxelEngine.Data;
using static VoxelEngine.Config.LiquidBarConfig;

namespace VoxelEngine.UI.Hud;

/// <summary>
/// The GL-free side of <c>ui-fragment.glsl</c>'s liquid bar (<c>uLiquid</c> 1), the look of the HUD's mana and
/// stamina bars: a tube of flowing liquid left of the fill edge (two drifting noise layers, a gloss line, motes
/// carried along), a white-hot edge that ripples and spills its glow onto the track, and a pale ghost where the
/// bar just drained from. <see cref="For"/> packs exactly what <c>LiquidBarRenderer</c> uploads as the
/// <c>uLiquid*</c> uniforms: every time curve (the scroll offsets, the pulse, the phase, the ghost) runs here on
/// the CPU and the shader only does the spatial work. Change the shader and this class together (shader-sync skill).
/// </summary>
public static class LiquidBar
{
    /// <summary>The bar's uniforms, one field per <c>uLiquid*</c> vec4 of ui-fragment.glsl (sizes in canvas units).</summary>
    /// <param name="Box">uLiquidBox: (size x, size y, fill edge x, drain ghost edge x).</param>
    /// <param name="Deep">uLiquidDeep: (r, g, b, bar opacity).</param>
    /// <param name="Bright">uLiquidBright: (r, g, b, edge strength).</param>
    /// <param name="Track">uLiquidTrack: the empty bar's color.</param>
    /// <param name="Flow">uLiquidFlow: (slow layer offset, fast layer offset, pulse factor, phase 0..1).</param>
    /// <param name="Shape">uLiquidShape: (art pixel size, noise cell size, edge glow reach, gloss strength).</param>
    /// <param name="Motes">uLiquidMotes: (drift in whole art pixels, density, strength, noise contrast).</param>
    public readonly record struct Inputs(Vector4 Box, Vector4 Deep, Vector4 Bright, Vector4 Track, Vector4 Flow,
        Vector4 Shape, Vector4 Motes);

    /// <summary>
    /// The uniforms for a bar of <paramref name="size"/> canvas units filled to <paramref name="share"/>, with its
    /// drain ghost reaching <paramref name="ghostShare"/> (never drawn short of the fill), at
    /// <paramref name="time"/> seconds.
    /// </summary>
    public static Inputs For(in LiquidBarStyle style, Rgba track, Vector2 size, float share, float ghostShare,
        float time)
    {
        share = MathUtils.Clamp01(share);
        ghostShare = MathF.Max(share, MathUtils.Clamp01(ghostShare));
        var deep = style.Deep.ToVector4();
        var bright = style.Bright.ToVector4();
        return new Inputs(
            new Vector4(size.X, size.Y, share * size.X, ghostShare * size.X),
            new Vector4(deep.X, deep.Y, deep.Z, Opacity),
            new Vector4(bright.X, bright.Y, bright.Z, EdgeStrength(share)),
            track.ToVector4(),
            new Vector4(Wrap(time * SlowFlowCellsPerSecond, NoisePeriodCells),
                Wrap(time * FastFlowCellsPerSecond, NoisePeriodCells),
                Pulse(time, style), Wrap(time * PhaseHz, 1f)),
            new Vector4(PixelSize, NoiseCellSize, EdgeGlowReach, GlossStrength),
            new Vector4(Wrap(MathF.Floor(time * MoteDriftPixelsPerSecond), MotePeriodPixels), MoteDensity,
                MoteStrength, NoiseContrast));
    }

    /// <summary>
    /// How strongly the fill edge shows (its glow and its ripple): full along the bar, fading to nothing over
    /// <see cref="Config.LiquidBarConfig.EdgeFadeShare"/> next to either end, so neither a full bar nor an empty
    /// one has a hot edge.
    /// </summary>
    public static float EdgeStrength(float share) =>
        MathUtils.Clamp01(MathF.Min(share, 1f - share) / EdgeFadeShare);

    /// <summary>The breath the fill's brightness is scaled by: between <c>1 - depth</c> and 1, once a period.</summary>
    public static float Pulse(float time, in LiquidBarStyle style) =>
        1f - style.PulseDepth * (0.5f - 0.5f * MathUtils.Oscillate(time, style.PulsePeriodSeconds));

    /// <summary>
    /// Where the drain ghost stands a step later: it never trails behind a rising fill (a refill carries it
    /// along) and closes on a fallen one at <see cref="Config.LiquidBarConfig.GhostDampRate"/>.
    /// </summary>
    public static float StepGhost(float ghost, float share, float deltaTime) =>
        MathF.Max(share, MathUtils.Damp(ghost, share, GhostDampRate, deltaTime));

    // value into [0, period), for a time that only grows
    private static float Wrap(float value, float period) => value - period * MathF.Floor(value / period);
}
