using System.Numerics;
using VoxelEngine.Effects.Sky;

namespace VoxelEngine.Config;

/// <summary>
/// Tuning for the surface biomes' own air (<see cref="SurfaceClimate"/>) and the screen-space mist that the biomes and
/// the weather share (<c>Mist</c>, <c>mist-fragment.glsl</c>). Each biome's tints are per-channel sRGB multipliers on
/// the sky palette; its mist density is per block at the mist's base (the ground under the eye).
/// </summary>
public static class AtmosphereConfig
{
    /// <summary>How fast the eye's surface atmosphere eases toward its biome's, per second.</summary>
    public const float EaseRate = 0.4f;

    /// <summary>How fast the mist's base (the ground height under the eye) follows the terrain, per second.</summary>
    public const float MistBaseEaseRate = 1.2f;

    /// <summary>A mist's height falloff when a biome names none (blocks).</summary>
    public const float DefaultMistHeightBlocks = 8f;

    /// <summary>The mist never takes more of a pixel than this, so the near world always shows through it.</summary>
    public const float MistMaxAmount = 0.94f;

    /// <summary>Blocks in front of the eye that hold no mist (the hand, a block right ahead).</summary>
    public const float MistStartBlocks = 1.5f;

    /// <summary>How far a sky pixel's ray reads as (blocks): the mist's thickness toward the horizon.</summary>
    public const float MistSkyDistanceBlocks = 900f;

    /// <summary>The densest a downward ray's pooling (weather) mist may grow below its base, as a multiple of the base
    /// density, so a deep valley seen from a peak fills with mist without going solid.</summary>
    public const float MistBelowBaseCap = 4f;

    /// <summary>How much of the sun's color the mist scatters toward an eye looking into the sun, and how tight that
    /// glow is (a cosine exponent).</summary>
    public const float MistSunScatter = 0.55f;
    public const float MistSunExponent = 10f;

    // ---- The biomes (sky hue, zenith mix, horizon mix, fog near, fog far, mist density, mist height, mist hue, mist
    // hue mix, twilight boost); every hue is sRGB and is scaled to the color it shifts, so night stays dark ----

    /// <summary>A temperate woodland: a faint green-gray ground mist that thickens at dawn and dusk.</summary>
    public static readonly SurfaceAtmosphere Forest = new(new(0.75f, 0.85f, 0.8f), 0f, 0.12f, 200f, 1800f,
        0.005f, 6f, new(0.78f, 0.86f, 0.8f), 0.4f, 3.5f);

    /// <summary>The sand seas: a warm tan haze on the horizon and a thin, high dust haze.</summary>
    public static readonly SurfaceAtmosphere Desert = new(new(0.92f, 0.8f, 0.6f), 0.1f, 0.45f, 150f, 1300f,
        0.0035f, 28f, new(0.95f, 0.8f, 0.55f), 0.7f, 1f);

    /// <summary>The open sea: a blue-gray sea haze low on the water.</summary>
    public static readonly SurfaceAtmosphere Ocean = new(new(0.65f, 0.78f, 0.85f), 0f, 0.2f, 200f, 1700f,
        0.004f, 6f, new(0.7f, 0.8f, 0.88f), 0.5f, 2f);

    /// <summary>The wide beaches: the sea's haze, brighter and a little warmer.</summary>
    public static readonly SurfaceAtmosphere Beach = new(new(0.72f, 0.82f, 0.86f), 0f, 0.18f, 220f, 1800f,
        0.003f, 5f, new(0.82f, 0.86f, 0.86f), 0.45f, 1.8f);

    /// <summary>The spruce woods: a cool blue-gray haze and a mist in the hollows.</summary>
    public static readonly SurfaceAtmosphere Taiga = new(new(0.7f, 0.78f, 0.86f), 0.1f, 0.3f, 150f, 1400f,
        0.008f, 8f, new(0.75f, 0.82f, 0.9f), 0.5f, 2.5f);

    /// <summary>The frozen plains: a pale, bright haze that closes the distance in, and a white ground mist.</summary>
    public static readonly SurfaceAtmosphere Frozen = new(new(0.86f, 0.9f, 0.96f), 0.15f, 0.45f, 120f, 1200f,
        0.01f, 10f, new(0.92f, 0.95f, 1f), 0.7f, 1.5f);

    /// <summary>The dry grassland: a faint golden haze.</summary>
    public static readonly SurfaceAtmosphere Steppe = new(new(0.9f, 0.85f, 0.7f), 0.05f, 0.25f, 200f, 1600f,
        0.003f, 8f, new(0.92f, 0.86f, 0.7f), 0.5f, 2f);

    /// <summary>The savanna: a golden heat haze over the grass.</summary>
    public static readonly SurfaceAtmosphere Savanna = new(new(0.95f, 0.82f, 0.6f), 0.1f, 0.4f, 180f, 1500f,
        0.004f, 18f, new(0.95f, 0.82f, 0.6f), 0.6f, 1.5f);

    /// <summary>The rainforest: a close, humid green haze and a heavy mist among the trunks.</summary>
    public static readonly SurfaceAtmosphere Jungle = new(new(0.6f, 0.8f, 0.62f), 0.12f, 0.45f, 60f, 750f,
        0.02f, 14f, new(0.7f, 0.85f, 0.7f), 0.65f, 1.8f);

    /// <summary>The volcanic province: an ashen, reddish-brown haze and a thick smoke that hides the distance.</summary>
    public static readonly SurfaceAtmosphere Charred = new(new(0.6f, 0.45f, 0.4f), 0.4f, 0.65f, 80f, 900f,
        0.014f, 20f, new(0.55f, 0.42f, 0.38f), 0.8f, 1f);

    /// <summary>The swamp: a murky olive haze and a low, thick ground mist over the pools that swells at dawn and dusk.</summary>
    public static readonly SurfaceAtmosphere Swamp = new(new(0.7f, 0.76f, 0.6f), 0.1f, 0.42f, 70f, 850f,
        0.022f, 6f, new(0.72f, 0.78f, 0.62f), 0.7f, 2.6f);

    /// <summary>The mangrove coast: a warm, salt-damp green haze and a low mist over the shallows.</summary>
    public static readonly SurfaceAtmosphere Mangrove = new(new(0.68f, 0.8f, 0.7f), 0.08f, 0.38f, 90f, 1000f,
        0.016f, 5f, new(0.74f, 0.84f, 0.76f), 0.6f, 2.2f);
}
