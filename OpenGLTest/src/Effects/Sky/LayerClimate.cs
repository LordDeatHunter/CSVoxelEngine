using System;
using System.Numerics;
using VoxelEngine.WorldGen.Hell;

namespace VoxelEngine.Effects.Sky;

/// <summary>
/// How the realm layers color the sky and the fog around the eye, GL-free: under
/// the barrier band, in hell, the sky palette (which the dome, the world fog and the clear color all
/// sample) turns to <see cref="SkyConfig.HellFogColor"/> and the fog closes in; above the solid cloud
/// slab it shifts toward a slightly deeper, brighter blue, fully so at the sky islands. Both amounts
/// are targets of the eye's height, ramped so crossing a boundary never pops, and eased in time like
/// the underwater and lava eye states (<see cref="Ease"/>). <c>FrameLighting</c> applies them
/// once a frame to the sRGB palette before it is decoded, so no shader changes: every
/// <c>SkySample</c> copy reads the shifted palette through its usual uniforms.
/// </summary>
public static class LayerClimate
{
    // Where hell begins in world space: the floor of the barrier band's lowest cell
    private const float HellTop = WorldGenerationConfig.HellTopY + 1f;

    /// <summary>The hell tint, decoded once to linear light, which is what the fog reads.</summary>
    public static readonly Vector3 HellFogColorLinear = ColorSpace.SrgbToLinear(SkyConfig.HellFogColor);

    /// <summary>
    /// Which hell layer the height <paramref name="y"/> lies in: -1 above hell, 0 for the first layer
    /// under the barrier, one more each layer down (<see cref="HellLayers"/>), with no bottom.
    /// </summary>
    public static int HellLayerIndex(float y) => HellLayers.LayerIndex(MathUtils.FloorToInt(y));

    /// <summary>
    /// The hell tint the eye at <paramref name="eyeY"/> should see, 0..1: exactly 0 at and above
    /// hell's top (the barrier band, the caves, the surface), rising smoothly to 1 over
    /// <see cref="SkyConfig.HellFogRampBlocks"/> below it and staying 1 all the way down.
    /// </summary>
    public static float HellTarget(float eyeY) =>
        MathUtils.SmoothStep(MathUtils.Clamp01((HellTop - eyeY) / SkyConfig.HellFogRampBlocks));

    /// <summary>
    /// The altitude shift the eye at <paramref name="eyeY"/> should see, 0..1: exactly 0 at and below
    /// the cloud slab's top, rising smoothly to 1 at the sky islands' bottom and staying 1 above.
    /// </summary>
    public static float AltitudeTarget(float eyeY) =>
        MathUtils.SmoothStep(MathUtils.Clamp01((eyeY - WorldGenerationConfig.CloudSlabTopY)
                                               / (WorldGenerationConfig.SkyIslandBottomY - WorldGenerationConfig.CloudSlabTopY)));

    /// <summary>The hell glow, decoded once to linear light.</summary>
    public static readonly Vector3 HellGlowLinear = ColorSpace.SrgbToLinear(SkyConfig.HellGlowColor);

    /// <summary>
    /// The linear light every fragment receives at hell amount <paramref name="hell"/> (0..1), whatever the sky
    /// reaches: none above hell, <see cref="SkyConfig.HellGlowColor"/> fully inside it, so the caverns' shapes read
    /// in a dim ember light instead of standing black between the lava's pools of light.
    /// </summary>
    public static Vector3 HellGlow(float hell) => HellGlowLinear * MathUtils.Clamp01(hell);

    /// <summary>Eases an amount toward its <paramref name="target"/> over <paramref name="dt"/>
    /// seconds (<see cref="SkyConfig.LayerFogEaseRate"/>), never past it.</summary>
    public static float Ease(float current, float target, float dt) =>
        MathUtils.Damp(current, target, SkyConfig.LayerFogEaseRate, dt);

    /// <summary>
    /// The sRGB <paramref name="palette"/> with the altitude shift (<paramref name="altitude"/>, a
    /// per-channel multiply by <see cref="SkyConfig.SkyAltitudeTint"/>, so night stays dark, then the haze: each color
    /// paled toward its own brightest channel, the horizon by <see cref="SkyConfig.SkyAltitudeHorizonHaze"/> and the
    /// zenith by <see cref="SkyConfig.SkyAltitudeZenithHaze"/>) and then
    /// the hell tint (<paramref name="hell"/>: zenith and horizon toward
    /// <see cref="SkyConfig.HellFogColor"/>, the sunset glow out). Both 0 leaves it unchanged.
    /// </summary>
    public static SkyPalette Apply(SkyPalette palette, float altitude, float hell)
    {
        altitude = MathUtils.Clamp01(altitude);
        var tint = Vector3.Lerp(Vector3.One, SkyConfig.SkyAltitudeTint, altitude);
        var zenith = Haze(Vector3.Min(palette.Zenith * tint, Vector3.One), altitude * SkyConfig.SkyAltitudeZenithHaze);
        var horizon = Haze(Vector3.Min(palette.Horizon * tint, Vector3.One), altitude * SkyConfig.SkyAltitudeHorizonHaze);
        hell = MathUtils.Clamp01(hell);
        return new SkyPalette(
            Vector3.Lerp(zenith, SkyConfig.HellFogColor, hell),
            Vector3.Lerp(horizon, SkyConfig.HellFogColor, hell),
            palette.Glow * (1f - hell));
    }

    // A color paled by amount toward the gray of its brightest channel: never brighter, so a night sky stays dark
    private static Vector3 Haze(Vector3 color, float amount) =>
        Vector3.Lerp(color, new Vector3(MathF.Max(color.X, MathF.Max(color.Y, color.Z))), amount);

    /// <summary>The dry world fog's near distance <paramref name="near"/> closed in toward
    /// <see cref="SkyConfig.SkyHazeNearBlocks"/> by the eased <paramref name="altitude"/> amount.</summary>
    public static float HazeFogNear(float near, float altitude) =>
        MathUtils.Lerp(near, MathF.Min(near, SkyConfig.SkyHazeNearBlocks), MathUtils.Clamp01(altitude));

    /// <summary>The dry world fog's far distance <paramref name="far"/> closed in toward
    /// <see cref="SkyConfig.SkyHazeFarBlocks"/> by the eased <paramref name="altitude"/> amount.</summary>
    public static float HazeFogFar(float far, float altitude) =>
        MathUtils.Lerp(far, MathF.Min(far, SkyConfig.SkyHazeFarBlocks), MathUtils.Clamp01(altitude));
}
