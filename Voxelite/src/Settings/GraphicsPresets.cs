using System;
using VoxelEngine.Chunks.Meshing;

namespace VoxelEngine.Settings;

/// <summary>
/// The preset table: one full <see cref="GraphicsOptions"/> per <see cref="GraphicsPreset"/>, as data. High is the
/// factory look (every option at its <c>VoxelEngine.Config</c> default, the mirror at medium resolution, the leaf fringe
/// fins to 64 blocks); Ultra raises the mirror to full resolution, filters the leaf shadows with anisotropy, draws every fin and sees farther; Medium takes the fast leaves, lets only the player push plants aside, ends the view with the shortest far distance and drops the godrays, the mirror's resolution and the shadow
/// quality to Medium; Low also drops the shadows (and their quality), the mirror, the bloom, the clouds, the contact
/// AO, the caustics, the underwater shafts, the leaf sway and the pushed plants. The look options that cost nothing (sun size and glow, waves, refraction) stay at their defaults
/// throughout, and every preset renders at the full window (<see cref="RenderScales.Full"/>): the render scale is the player's own lever. The settings page's preset selector shows <see cref="Shown"/>: the preset last picked while every
/// option still equals it, so any single edit afterwards turns it to Custom.
/// </summary>
public static class GraphicsPresets
{
    private static readonly GraphicsOptions High = new(
        Shadows: LightingConfig.ShadowsEnabled,
        ShadowQuality: ShadowQualities.High,
        Leaves: LeafStyle.Fancy,
        FringeDistance: HighFringeDistance,
        Godrays: PostProcessConfig.GodraysEnabled,
        ContactAo: PostProcessConfig.ContactAoEnabled,
        LeafSway: SurfaceShadingConfig.LeafSwayStrength,
        FloraPush: FloraPushLevels.AllMobs,
        SunSize: SkyConfig.SunAngularRadiusDeg,
        SunGlow: SkyConfig.SunGlowIntensity,
        Bloom: PostProcessConfig.BloomStrength,
        CloudOpacity: SkyConfig.CloudOpacity,
        WaterReflections: true,
        ReflectionIndex: 1,
        WaterWaves: WaterRenderConfig.WaterNormalScale,
        WaterRefraction: WaterRenderConfig.WaterRefractStrength,
        WaterCaustics: WaterRenderConfig.WaterCausticStrength,
        WaterSunShafts: WaterRenderConfig.WaterRayStrength,
        RenderScale: RenderScales.Full,
        FarDistance: 1);

    // 64 blocks: past it a fin covers few pixels, while a canopy seen at a grazing angle stacks them many layers deep, in
    // the camera pass and the near shadow map alike (PERF.md F36, F76)
    private const int HighFringeDistance = 1;

    private static readonly GraphicsOptions Medium = High with
    {
        Leaves = LeafStyle.Fast,
        Godrays = false,
        ReflectionIndex = 0,
        ShadowQuality = ShadowQualities.Medium,
        FloraPush = FloraPushLevels.PlayerOnly,
        FarDistance = FarDistances.Shortest,
    };

    private static readonly GraphicsOptions[] Table =
    [
        Medium with
        {
            Shadows = false,
            ShadowQuality = ShadowQualities.Low,
            ContactAo = false,
            LeafSway = 0f,
            FloraPush = FloraPushLevels.Disabled,
            Bloom = 0f,
            CloudOpacity = 0f,
            WaterReflections = false,
            WaterCaustics = 0f,
            WaterSunShafts = 0f,
        },
        Medium,
        High,
        High with { ReflectionIndex = 2, ShadowQuality = ShadowQualities.Ultra, FringeDistance = FringeDistance.All, FarDistance = 2 },
    ];

    /// <summary>Every preset, cheapest first.</summary>
    public static ReadOnlySpan<GraphicsPreset> All => [GraphicsPreset.Low, GraphicsPreset.Medium, GraphicsPreset.High, GraphicsPreset.Ultra];

    /// <summary>The options of <paramref name="preset"/>.</summary>
    public static GraphicsOptions Of(GraphicsPreset preset) => Table[(int)preset];

    /// <summary>What the preset selector shows: <paramref name="picked"/> while <paramref name="current"/> still holds
    /// every one of its options, otherwise null (Custom), even when an edit happened to land on another preset's set.</summary>
    public static GraphicsPreset? Shown(GraphicsPreset? picked, GraphicsOptions current) =>
        picked is { } preset && Of(preset) == current ? preset : null;

    /// <summary>The preset whose every option equals <paramref name="options"/>, or null (Custom): what a settings
    /// file from before the selector was saved is taken to have picked.</summary>
    public static GraphicsPreset? Matching(GraphicsOptions options)
    {
        foreach (var preset in All)
            if (Of(preset) == options)
                return preset;
        return null;
    }
}
