using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content;

namespace VoxelEngine.Effects.Surfaces;

/// <summary>
/// GL-free twin of the sand wind ripples in test-fragment.glsl: fine stripes that lie across the
/// wind on the up faces of a block flagged <c>windRipples</c> (sand), like the ripples on a dune.
/// Each ripple rises over a long windward side and drops over a short lee, the crests meander on a
/// slow value noise, and the pattern is snapped to the 32-texel tile grid so a stripe steps in whole
/// texels like the art. A face shades by a sun-free crest-light, trough-dark share plus the sun's
/// light on the ripple's tilted sides (strongest with a low sun, gone at night and in shadow).
/// Static: sand ripples do not move in the time a player watches. Float math, so it follows the
/// shader closely but not to the last bit.
/// </summary>
public static class SandRipple
{
    /// <summary>Texels per block, the shader's <c>SnowTexels</c> (the atlas tile size).</summary>
    public const float Texels = 32f;

    // How much the windward and lee sides tilt toward and away from the sun, relative to each other
    private const float StossTilt = 0.45f;
    private const float LeeTilt = 1f;

    /// <summary>How many distinct ripple tiles the shader takes (<c>uSandRippleLayers</c> is a vec4).</summary>
    public const int MaxLayers = 4;

    /// <summary>
    /// The shader's <c>uSandRippleLayers</c>: the distinct top tiles of the blocks flagged
    /// <see cref="BlockType.WindRipples"/>, in ascending order, -1 in every unused slot. More than
    /// <see cref="MaxLayers"/> tiles is a content error.
    /// </summary>
    public static Vector4 Layers(IEnumerable<BlockType> blocks)
    {
        var tiles = blocks.Where(b => b.WindRipples).Select(b => (float)b.Top).Distinct().Order().ToArray();
        if (tiles.Length > MaxLayers)
            throw new InvalidOperationException(
                $"{tiles.Length} windRipples tiles, but the ripple shader takes at most {MaxLayers}.");
        var slots = new[] { -1f, -1f, -1f, -1f };
        tiles.CopyTo(slots, 0);
        return new Vector4(slots[0], slots[1], slots[2], slots[3]);
    }

    /// <summary>
    /// The shader's <c>uSandRippleReach</c>: how far a slice may lie from its slot in <see cref="Layers"/> and still be
    /// that tile. A half for a plain tile; for the middle one of an <see cref="EdgeSheets"/> sheet as far as the sheet's
    /// other tiles lie, so the ripples run on over what the sand lays on its neighbors.
    /// </summary>
    public static Vector4 Reach(IEnumerable<BlockType> blocks)
    {
        var layers = Layers(blocks);
        var sheets = blocks.Where(b => b is { WindRipples: true, Spreads: true }).Select(b => (float)b.Top).ToHashSet();
        var reach = new Vector4(0.5f);
        for (var i = 0; i < MaxLayers; i++)
            if (sheets.Contains(layers[i])) reach[i] += EdgeSheets.Cells * EdgeSheets.Cells / 2;
        return reach;
    }

    /// <summary>Whether a face carries ripples: a ripple tile's up face, never a swaying plant.</summary>
    public static bool Applies(bool rippleTile, bool upFace, bool swaying) => rippleTile && upFace && !swaying;

    /// <summary>The center of the tile texel <paramref name="worldXZ"/> falls in.</summary>
    public static Vector2 Snap(Vector2 worldXZ) =>
        (new Vector2(MathF.Floor(worldXZ.X * Texels), MathF.Floor(worldXZ.Y * Texels)) + new Vector2(0.5f)) / Texels;

    /// <summary>Where along its ripple a (snapped) point lies, 0..1: the windward side is the first
    /// <see cref="SurfaceShadingConfig.SandRippleStossShare"/> of it.</summary>
    public static float Phase(Vector2 p)
    {
        var wd = Vector2.Normalize(SurfaceShadingConfig.SandRippleWind);
        var along = Vector2.Dot(p, wd);
        var across = Vector2.Dot(p, new Vector2(-wd.Y, wd.X));
        var meander = SurfaceShadingConfig.SandRippleMeanderBlocks * (LavaPulse.ValueNoise(p * 0.09f) - 0.5f)
                      + 0.35f * MathF.Sin(across * 0.41f);
        var phase = (along + meander) / SurfaceShadingConfig.SandRippleWavelengthBlocks;
        return phase - MathF.Floor(phase);
    }

    /// <summary>The ripple's height at a phase, 0 in a trough and 1 on a crest.</summary>
    public static float Height(float phase)
    {
        var stoss = SurfaceShadingConfig.SandRippleStossShare;
        return phase < stoss ? phase / stoss : (1f - phase) / (1f - stoss);
    }

    /// <summary>How strong the ripples are around a point, 0.45..1: calm and lively patches.</summary>
    public static float Amplitude(Vector2 p) => 0.45f + 0.55f * LavaPulse.ValueNoise(p * 0.05f + new Vector2(17.3f, 4.1f));

    /// <summary>
    /// The share of its own lit color a ripple face gains (positive) or loses at world position
    /// <paramref name="worldXZ"/>, before the distance fade: the ambient crest term plus the sun's
    /// term, which reads how far the sun (<paramref name="sunDir"/>, unit) lies along the wind and is
    /// scaled by <paramref name="sunGate"/> (0 at night or in shadow, 1 in full sun).
    /// </summary>
    public static float Shade(Vector2 worldXZ, Vector3 sunDir, float sunGate)
    {
        var p = Snap(worldXZ);
        var phase = Phase(p);
        var wd = Vector2.Normalize(SurfaceShadingConfig.SandRippleWind);
        // The windward side rises downwind, so it faces upwind: lit by a sun that lies upwind
        var tilt = phase < SurfaceShadingConfig.SandRippleStossShare ? StossTilt : -LeeTilt;
        var toward = -Vector2.Dot(wd, new Vector2(sunDir.X, sunDir.Z));
        var ambient = SurfaceShadingConfig.SandRippleAmbientShare * (2f * Height(phase) - 1f);
        var sun = (1f - SurfaceShadingConfig.SandRippleAmbientShare) * tilt * toward * sunGate;
        return SurfaceShadingConfig.SandRippleStrength * Amplitude(p) * Math.Clamp(ambient + sun, -1f, 1f);
    }

    /// <summary>1 near the eye, easing to 0 between the ripples' fade distances.</summary>
    public static float Fade(float distance) =>
        1f - MathUtils.SmoothStep(SurfaceShadingConfig.SandRippleFadeNearBlocks,
            SurfaceShadingConfig.SandRippleFadeFarBlocks, distance);
}
