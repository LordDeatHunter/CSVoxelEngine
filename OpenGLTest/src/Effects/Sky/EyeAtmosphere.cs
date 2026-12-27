using System;
using System.Numerics;
using VoxelEngine.Weather;
using VoxelEngine.WorldGen;

namespace VoxelEngine.Effects.Sky;

/// <summary>
/// The open air around the eye, eased once a frame (<see cref="Update"/>) and read by <c>FrameLighting</c>, GL-free:
/// the surface biome's own air (<see cref="SurfaceClimate"/>) and the weather as it shows there
/// (<see cref="LocalWeather"/>), both faded by how much of the open surface the eye is in — under the sky rather than
/// a roof or a cave (the eased sky light at the eye), and below the cloud slab rather than among the sky islands or in hell.
/// It shifts the sky palette (<see cref="ApplyPalette"/>: the biome's tints, an overcast's gray, a storm's dark and a
/// lightning flash), dims the sun and the clouds, closes the dry fog in (<see cref="FogNear"/>, <see cref="FogFar"/>),
/// sums the biome's ground mist and the weather's into one <see cref="MistParams"/> (<see cref="MistFor"/>) and gives
/// the mist weather's all-round veil (<see cref="VeilFor"/>).
/// </summary>
public sealed class EyeAtmosphere
{
    private SurfaceAtmosphere _surface = SurfaceAtmosphere.Neutral;
    private LocalWeather _weather = LocalWeather.None;
    private float _outdoor = 1f;
    private float _mistBaseY = WorldGenerationConfig.SeaLevel;
    private bool _hasBase;
    private float _flash;
    private float _twilight;

    // The weather's mist hues, decoded once: the mist is mixed in linear light
    private static readonly Vector3 RainHue = ColorSpace.SrgbToLinear(WeatherConfig.RainMistHue);
    private static readonly Vector3 SnowHue = ColorSpace.SrgbToLinear(WeatherConfig.SnowMistHue);
    private static readonly Vector3 DustHue = ColorSpace.SrgbToLinear(WeatherConfig.DustMistHue);
    private static readonly Vector3 MistHue = ColorSpace.SrgbToLinear(WeatherConfig.MistHue);

    /// <summary>The eased weather at the eye (what falls, the cloud cover and the storm), before the outdoor share:
    /// the precipitation pass keeps falling outside a window while the fog and mist fade indoors.</summary>
    public LocalWeather Weather => _weather;

    /// <summary>This frame's lightning flash, 0..1.</summary>
    public float Flash => _flash;

    /// <summary>The eased share of open sky at the eye, 0 underground (or indoors) and 1 in the open; the weather
    /// and the surface ambience fade by it.</summary>
    public float Outdoor => _outdoor;

    /// <summary>
    /// Eases the air toward the eye's state over <paramref name="dt"/> seconds: <paramref name="biome"/> the surface
    /// biome under it, <paramref name="weather"/> the world's weather at the clock <paramref name="time"/>, its climate
    /// (<paramref name="climateKnown"/>, <paramref name="warmth"/>, <paramref name="wetness"/>),
    /// <paramref name="altitude"/> and <paramref name="hell"/> the realm layer amounts (<c>LayerClimate</c>),
    /// <paramref name="skyLight"/> the voxel sky light at the eye (0..1) and <paramref name="groundY"/> the terrain
    /// height under it (null when the column is unknown), which the mist settles on. <paramref name="twilight"/> is
    /// the palette's dusk amount, which thickens a biome's ground mist.
    /// </summary>
    public void Update(float dt, double time, Biome biome, in WeatherState weather, bool climateKnown, float warmth,
        float wetness, float altitude, float hell, float skyLight, float? groundY, float twilight)
    {
        var reach = LocalWeather.Reach(altitude, hell);
        _outdoor = MathUtils.Damp(_outdoor, MathUtils.SmoothStep(0.4f, 0.9f, skyLight), WeatherConfig.OutdoorEaseRate, dt);
        _surface = SurfaceClimate.Ease(_surface, SurfaceClimate.Target(biome, reach), dt);
        _weather = LocalWeather.Ease(_weather, LocalWeather.Resolve(weather, climateKnown, warmth, wetness, reach), dt);
        _flash = Lightning.Flash(time, _weather.Storm);
        _twilight = twilight;
        if (groundY is not { } ground) return;
        _mistBaseY = _hasBase ? MathUtils.Damp(_mistBaseY, ground, AtmosphereConfig.MistBaseEaseRate, dt) : ground;
        _hasBase = true;
    }

    /// <summary>
    /// The sRGB palette under this air: the biome's tints, then toward an overcast gray of the horizon's own
    /// luminance (so night stays dark) by the cloud cover and darker still by the storm, the sunset glow dimmed with
    /// them, and a lightning flash brightening it all.
    /// </summary>
    public SkyPalette ApplyPalette(SkyPalette palette)
    {
        palette = SurfaceClimate.Apply(palette, _surface);
        var cover = _weather.Cloudiness * WeatherConfig.OvercastSkyMix;
        var luma = Vector3.Dot(palette.Horizon, new Vector3(0.299f, 0.587f, 0.114f));
        var gray = new Vector3(luma * MathUtils.Lerp(WeatherConfig.OvercastSkyBrightness, WeatherConfig.StormSkyBrightness,
            _weather.Storm));
        var lift = 1f + _flash * WeatherConfig.LightningSkyBoost;
        return new SkyPalette(
            Vector3.Min(Vector3.Lerp(palette.Zenith, gray, cover) * lift, Vector3.One),
            Vector3.Min(Vector3.Lerp(palette.Horizon, gray, cover) * lift, Vector3.One),
            palette.Glow * (1f - cover));
    }

    /// <summary>The share of the direct sun (and of the sky's discs and stars) the cloud cover leaves.</summary>
    public float SunShare => MathUtils.Lerp(1f, WeatherConfig.OvercastSunShare, _weather.Cloudiness * _weather.Cloudiness);

    /// <summary>The share of the shadow strength the cloud cover leaves: diffuse light casts soft shadows.</summary>
    public float ShadowShare => MathUtils.Lerp(1f, WeatherConfig.OvercastShadowShare, _weather.Cloudiness * _weather.Cloudiness);

    /// <summary>The cloud layer's light as a share of its clear light: white clouds gray with the cover and go dark
    /// gray in a storm; a lightning flash lights them from inside.</summary>
    public float CloudLight =>
        MathUtils.Lerp(1f, WeatherConfig.OvercastCloudLight, _weather.Cloudiness)
        * MathUtils.Lerp(1f, WeatherConfig.StormCloudLight / WeatherConfig.OvercastCloudLight, _weather.Storm)
        + _flash * WeatherConfig.LightningSkyBoost;

    /// <summary>The factor the ambient light takes: a lightning flash's burst.</summary>
    public float AmbientBoost => 1f + _flash * WeatherConfig.LightningAmbientBoost * _outdoor;

    /// <summary>The dry fog's near distance: the biome's, closed in by heavy weather and mist outdoors.</summary>
    public float FogNear(float dryNear) => WeatherFog(MathUtils.Lerp(dryNear, _surface.FogNearBlocks, _outdoor),
        WeatherConfig.RainFogNearBlocks, WeatherConfig.SnowFogNearBlocks, WeatherConfig.DustFogNearBlocks,
        WeatherConfig.MistFogNearBlocks, null);

    /// <summary>The dry fog's far distance: the biome's, pulled in by an overcast and closed in by heavy weather and
    /// mist. <paramref name="scale"/> is how much farther the clear air reaches than at the shortest far distance
    /// (<c>FarDistances.FogScale</c>), the overcast's distance included.</summary>
    public float FogFar(float dryFar, float scale = 1f) => WeatherFog(MathUtils.Lerp(dryFar, _surface.FogFarBlocks, _outdoor) * scale,
        WeatherConfig.RainFogFarBlocks, WeatherConfig.SnowFogFarBlocks, WeatherConfig.DustFogFarBlocks,
        WeatherConfig.MistFogFarBlocks, WeatherConfig.OvercastFogFarBlocks * scale);

    // A distance moved toward each form's heavy-weather distance by how hard that form comes down or the mist lies (the
    // strongest wins), and toward the overcast's by the cover; never further out than it was
    private float WeatherFog(float clear, float rain, float snow, float dust, float mist, float? overcast)
    {
        var d = clear;
        if (overcast is { } o) d = MathF.Min(d, MathUtils.Lerp(clear, o, _weather.Cloudiness * _outdoor));
        d = MathF.Min(d, MathUtils.Lerp(clear, rain, _weather.Rain * _outdoor));
        d = MathF.Min(d, MathUtils.Lerp(clear, snow, _weather.Snow * _outdoor));
        d = MathF.Min(d, MathUtils.Lerp(clear, mist, _weather.Mist * _outdoor));
        return MathF.Min(d, MathUtils.Lerp(clear, dust, _weather.Dust * _outdoor));
    }

    /// <summary>
    /// This frame's mist over <paramref name="horizonLinear"/>, the sky's decoded horizon color: the biome's ground
    /// mist (thicker at twilight) plus the weather's and the mist weather's ground-hugging layer, its color the horizon
    /// moved toward the biome's mist hue and each form's, weighed by how much of the density each brings, its height
    /// falloff likewise, all faded by the outdoor share and gone with <paramref name="fade"/> at 0 (under water, in
    /// lava).
    /// </summary>
    public MistParams MistFor(Vector3 horizonLinear, float fade)
    {
        var share = _outdoor * MathUtils.Clamp01(fade);
        if (share <= 0f) return MistParams.None;
        var biome = SurfaceClimate.MistDensity(_surface, _twilight);
        var rain = _weather.Rain * WeatherConfig.RainMistDensity;
        var snow = _weather.Snow * WeatherConfig.SnowMistDensity;
        var dust = _weather.Dust * WeatherConfig.DustMistDensity;
        var cover = _weather.Cloudiness * WeatherConfig.OvercastMistDensity;
        var ground = _weather.Mist * WeatherConfig.MistGroundDensity;
        var total = biome + rain + snow + dust + cover + ground;
        if (total <= 1e-6f) return MistParams.None;

        var mix = WeatherConfig.WeatherMistHueMix;
        var color = (SurfaceAtmosphere.TowardHue(horizonLinear, ColorSpace.SrgbToLinear(_surface.MistHue), _surface.MistHueMix)
                       * (biome + cover)
                     + SurfaceAtmosphere.TowardHue(horizonLinear, RainHue, mix, WeatherConfig.RainMistBrightness) * rain
                     + SurfaceAtmosphere.TowardHue(horizonLinear, SnowHue, mix, WeatherConfig.SnowMistBrightness) * snow
                     + SurfaceAtmosphere.TowardHue(horizonLinear, DustHue, mix, WeatherConfig.DustMistBrightness) * dust
                     + MistColor(horizonLinear) * ground)
                    / total;
        // The falling weather's share lifts the mist higher than a biome's ground mist; the mist weather keeps its own
        var height = (_surface.MistHeightBlocks * (biome + cover)
                      + WeatherConfig.WeatherMistHeightBlocks * (rain + snow + dust)
                      + WeatherConfig.MistGroundHeightBlocks * ground) / total;
        // The weather's mist pools in the valleys; the biome's own and the overcast's hug the ground the eye looks at
        var pool = (rain + snow + dust + ground) / total;
        return new MistParams(total * share, height, _mistBaseY, color, AtmosphereConfig.MistMaxAmount, pool);
    }

    /// <summary>
    /// The mist weather's all-round veil over <paramref name="horizonLinear"/>: a density growing with the square of
    /// the eased strength and a cap growing with it (a light mist only softens the distance and leaves the sky showing
    /// through, a full one closes the view to a few dozen blocks), faded like <see cref="MistFor"/> by the outdoor share
    /// and <paramref name="fade"/>.
    /// </summary>
    public MistVeil VeilFor(Vector3 horizonLinear, float fade)
    {
        var m = _weather.Mist * _outdoor * MathUtils.Clamp01(fade);
        if (m <= 0f) return MistVeil.None;
        return new MistVeil(WeatherConfig.MistVeilDensity * m * m, MistColor(horizonLinear),
            WeatherConfig.MistVeilMaxAmount * m);
    }

    // The mist weather's color: the horizon moved toward its pale hue, so dawn warms it and night darkens it
    private static Vector3 MistColor(Vector3 horizonLinear) =>
        SurfaceAtmosphere.TowardHue(horizonLinear, MistHue, WeatherConfig.MistHueMix, WeatherConfig.MistBrightness);

    /// <summary>Drops the eased state with the world it belongs to.</summary>
    public void Reset()
    {
        _surface = SurfaceAtmosphere.Neutral;
        _weather = LocalWeather.None;
        _outdoor = 1f;
        _hasBase = false;
        _flash = 0f;
    }
}
