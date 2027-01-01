using System;
using System.Numerics;
using VoxelEngine.WorldGen.Hell;

namespace VoxelEngine.Effects.Sky;

/// <summary>
/// How the realm layers color the sky and the fog around the eye, GL-free: under
/// the barrier band, in hell, the sky palette (which the dome, the world fog and the clear color all
/// sample) turns to <see cref="SkyConfig.HellFogColor"/> and the fog closes in; above the solid cloud
/// slab it shifts toward a pale, hazy cyan, fully so at the sky islands, deeper toward the ground. Both amounts
/// are targets of the eye's height, ramped so crossing a boundary never pops, and eased in time like
/// the underwater and lava eye states (<see cref="Ease"/>). <c>FrameLighting</c> applies them
/// once a frame to the sRGB palette before it is decoded, so every <c>SkySample</c> copy reads the shifted palette through
/// its usual uniforms. The sky's ambient floor (<see cref="SkyFloor"/>) alone goes by the lit surface's height.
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

    /// <summary>The linear light the sky realm throws on what no skylight reaches, before <see cref="SkyFloorShare"/>: a
    /// share of the frame's <paramref name="ambient"/>, so a hull is dark blue-gray rock by day and dark at night.</summary>
    public static Vector3 SkyFloor(Vector3 ambient) => ambient * SkyConfig.SkyFloorColor;

    /// <summary>The height the sky floor starts at and one over the blocks it comes in over: the cloud slab's top to the sky
    /// islands' bottom, so nothing on the surface or under it ever sees it. The shader's <c>uSkyFloorRise</c>.</summary>
    public static readonly Vector2 SkyFloorRise = new(WorldGenerationConfig.CloudSlabTopY,
        1f / (WorldGenerationConfig.SkyIslandBottomY - WorldGenerationConfig.CloudSlabTopY));

    /// <summary>
    /// How much of the sky floor a surface at height <paramref name="y"/> gets: none at and below the cloud slab, all of it
    /// from the islands' bottom up, only where the skylight <paramref name="sun"/> (0..1) fails, and a little more on a face
    /// looking down (<paramref name="up"/>, its normal's Y). Reference of <c>SkyFloorShare</c> in test-fragment.glsl.
    /// </summary>
    public static float SkyFloorShare(float y, float sun, float up) =>
        MathUtils.SmoothStep(MathUtils.Clamp01((y - SkyFloorRise.X) * SkyFloorRise.Y)) * (1f - MathUtils.Clamp01(sun)) * (1f - 0.18f * up);

    /// <summary>Eases an amount toward its <paramref name="target"/> over <paramref name="dt"/>
    /// seconds (<see cref="SkyConfig.LayerFogEaseRate"/>), never past it.</summary>
    public static float Ease(float current, float target, float dt) =>
        MathUtils.Damp(current, target, SkyConfig.LayerFogEaseRate, dt);

    /// <summary>
    /// The sRGB <paramref name="palette"/> with the altitude shift (<paramref name="altitude"/>, a
    /// per-channel multiply by <see cref="SkyConfig.SkyAltitudeTint"/>, so night stays dark, then the haze: each color
    /// paled toward its own brightest channel, the horizon by <see cref="SkyConfig.SkyAltitudeHorizonHaze"/> and the
    /// zenith by <see cref="SkyConfig.SkyAltitudeZenithHaze"/>, and under the horizon a deeper blue than the horizon's own,
    /// <see cref="SkyConfig.SkyAltitudeDeepTint"/>) and then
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
        var deepShare = altitude * (1f - hell);
        return new SkyPalette(
            Vector3.Lerp(zenith, SkyConfig.HellFogColor, hell),
            Vector3.Lerp(horizon, SkyConfig.HellFogColor, hell),
            palette.Glow * (1f - hell)) { Deep = deepShare > 0f ? new Vector4(horizon * SkyConfig.SkyAltitudeDeepTint, deepShare) : Vector4.Zero };
    }

    // A color paled by amount toward the gray of its brightest channel: never brighter, so a night sky stays dark
    private static Vector3 Haze(Vector3 color, float amount) =>
        Vector3.Lerp(color, new Vector3(MathF.Max(color.X, MathF.Max(color.Y, color.Z))), amount);

    /// <summary>The dry world fog's near distance <paramref name="near"/> closed in toward
    /// <see cref="SkyConfig.SkyHazeNearBlocks"/> by the eased <paramref name="altitude"/> amount.</summary>
    public static float HazeFogNear(float near, float altitude) =>
        MathUtils.Lerp(near, MathF.Min(near, SkyConfig.SkyHazeNearBlocks), MathUtils.Clamp01(altitude));

    /// <summary>The dry world fog's far distance <paramref name="far"/> closed in toward
    /// <see cref="SkyConfig.SkyHazeFarBlocks"/> by the eased <paramref name="altitude"/> amount; <paramref name="scale"/>
    /// moves the haze out with the clear air's (<c>FarDistances.FogScale</c>).</summary>
    public static float HazeFogFar(float far, float altitude, float scale = 1f) =>
        MathUtils.Lerp(far, MathF.Min(far, SkyConfig.SkyHazeFarBlocks * scale), MathUtils.Clamp01(altitude));
}
