using System.Numerics;

namespace VoxelEngine.Config;

/// <summary>
/// Tuning for the dynamic weather (<c>Weather/</c>): how long a spell of weather lasts and how it is drawn, what each
/// kind does to the sky, the clouds, the fog and the mist, and the falling rain, snow and blown dust.
/// </summary>
public static class WeatherConfig
{
    // ---- The cycle (WeatherCycle) ----

    /// <summary>Seconds one spell of weather lasts before the next is drawn (a quarter of a day).</summary>
    public const double SpellSeconds = SkyConfig.DayLengthSeconds * 0.25;

    /// <summary>Seconds at the start of a spell over which the weather blends from the last one into it.</summary>
    public const double TransitionSeconds = 150.0;

    /// <summary>Relative chances of the kinds a spell draws: clear, overcast, rain, storm.</summary>
    public const float ClearChance = 0.46f;
    public const float OvercastChance = 0.2f;
    public const float RainChance = 0.22f;
    public const float StormChance = 0.12f;

    /// <summary>The lowest strength a drawn spell of rain or storm takes; the strongest is 1.</summary>
    public const float MinSpellStrength = 0.35f;

    /// <summary>The cloud cover of clear weather and of an overcast sky (rain and storms take the whole sky).</summary>
    public const float ClearCloudiness = 0.08f;
    public const float OvercastCloudiness = 0.7f;

    /// <summary>The longest a <c>/weather</c> command holds its kind, in seconds.</summary>
    public const double MaxForcedSeconds = SkyConfig.DayLengthSeconds * 4.0;

    /// <summary>How long a <c>/weather</c> command holds its kind when no duration is given.</summary>
    public const double DefaultForcedSeconds = SpellSeconds;

    // ---- The local form (LocalWeather) ----

    /// <summary>Coldness (<c>EyeClimate.Coldness</c>) where precipitation starts turning to snow, and where it is all
    /// snow.</summary>
    public const float SnowColdStart = 0.35f;
    public const float SnowColdFull = 0.6f;

    /// <summary>How fast the local weather eases toward its target, per second (a border crossing, a front).</summary>
    public const float LocalEaseRate = 0.35f;

    /// <summary>How fast the eye's outdoor share (the open sky over it) eases, per second.</summary>
    public const float OutdoorEaseRate = 1.5f;

    // ---- What it does to the frame (WeatherAtmosphere) ----

    /// <summary>The sky's zenith and horizon under a full overcast, as a share of the clear sky's brightness: the
    /// palette moves toward a gray of the horizon's luminance times this.</summary>
    public const float OvercastSkyBrightness = 0.72f;

    /// <summary>How far an overcast pulls the sky toward its gray, at full cloudiness.</summary>
    public const float OvercastSkyMix = 0.85f;

    /// <summary>The gray a storm darkens the sky and the clouds further toward, as a brightness share.</summary>
    public const float StormSkyBrightness = 0.45f;

    /// <summary>The direct sun's share left under a full overcast, and the shadow strength's.</summary>
    public const float OvercastSunShare = 0.35f;
    public const float OvercastShadowShare = 0.25f;

    /// <summary>The cloud layer's light under full cloud cover and a full storm, as a share of its clear light:
    /// white clouds go gray and then dark gray.</summary>
    public const float OvercastCloudLight = 0.62f;
    public const float StormCloudLight = 0.3f;

    /// <summary>The dry fog range at full rain, snow or dust (blocks): heavy weather closes the distance in.</summary>
    public const float RainFogNearBlocks = 30f;
    public const float RainFogFarBlocks = 420f;
    public const float SnowFogNearBlocks = 12f;
    public const float SnowFogFarBlocks = 220f;
    public const float DustFogNearBlocks = 10f;
    public const float DustFogFarBlocks = 180f;

    /// <summary>The fog range an overcast alone pulls toward at full cloudiness.</summary>
    public const float OvercastFogFarBlocks = 1100f;

    /// <summary>Mist density added at full rain, snow and dust, and by a full overcast alone (per block).</summary>
    public const float RainMistDensity = 0.022f;
    public const float SnowMistDensity = 0.03f;
    public const float DustMistDensity = 0.04f;
    public const float OvercastMistDensity = 0.004f;

    /// <summary>The mist's height falloff (blocks) under heavy weather: rain and snow fill the air higher than a
    /// biome's ground mist.</summary>
    public const float WeatherMistHeightBlocks = 40f;

    /// <summary>The mist's hue under each form (sRGB, scaled to the horizon's brightness times the form's brightness
    /// below, and mixed in by <see cref="WeatherMistHueMix"/>): rain grays it, snow whitens it, dust browns it.</summary>
    public static readonly Vector3 RainMistHue = new(0.62f, 0.66f, 0.72f);
    public static readonly Vector3 SnowMistHue = new(0.93f, 0.95f, 1f);
    public static readonly Vector3 DustMistHue = new(0.85f, 0.68f, 0.45f);
    public const float RainMistBrightness = 0.85f;
    public const float SnowMistBrightness = 1.25f;
    public const float DustMistBrightness = 1f;
    public const float WeatherMistHueMix = 0.85f;

    // ---- Lightning ----

    /// <summary>Strikes per second at a full storm.</summary>
    public const float LightningPerSecond = 0.11f;

    /// <summary>Seconds a strike's flash lasts, and the extra flicker inside it.</summary>
    public const float LightningFlashSeconds = 0.45f;

    /// <summary>How bright a strike lights the sky, the clouds and the shaded faces, as an added share.</summary>
    public const float LightningSkyBoost = 2.2f;
    public const float LightningAmbientBoost = 1.6f;

    // ---- Falling precipitation (PrecipitationRenderer) ----

    /// <summary>Half the side of the box around the eye that holds the drops (blocks), and its height.</summary>
    public const int PrecipitationRadiusBlocks = 24;
    public const float PrecipitationHeightBlocks = 36f;

    /// <summary>Drops in the box at full strength for each form; a weaker spell draws a share of them.</summary>
    public const int RainDropsMax = 14000;
    public const int SnowFlakesMax = 6000;
    public const int DustMotesMax = 5000;

    /// <summary>Fall speeds (blocks per second) and the horizontal drift a full wind gives each form.</summary>
    public const float RainFallSpeed = 26f;
    public const float SnowFallSpeed = 2.2f;
    public const float DustFallSpeed = 0.6f;
    public const float RainWindDrift = 3.5f;
    public const float SnowWindDrift = 1.6f;
    public const float DustWindDrift = 14f;

    /// <summary>Rain landings sampled a second at full rain within the radius (blocks) around the eye
    /// (<c>RainRipples</c>), at most so many a frame; each that lands on water starts a ripple of that strength (0..1)
    /// and size (a player-sized crossing is 1).</summary>
    public const float RainRipplesPerSecond = 14f;
    public const int RainRipplesMaxPerFrame = 4;
    public const float RainRippleRadiusBlocks = 10f;
    public const float RainRippleStrength = 0.3f;
    public const float RainRippleScale = 0.55f;

    /// <summary>A rain streak's length and width, a snowflake's and a dust mote's size (blocks).</summary>
    public const float RainStreakLength = 0.9f;
    public const float RainStreakWidth = 0.035f;
    public const float SnowFlakeSize = 0.09f;
    public const float DustMoteSize = 0.05f;

    /// <summary>Seconds between refreshes of the roof map that keeps the drops out from under cover.</summary>
    public const float OcclusionRefreshSeconds = 0.3f;
}
