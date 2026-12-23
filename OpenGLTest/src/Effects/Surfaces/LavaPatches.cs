using System;
using System.Numerics;

namespace VoxelEngine.Effects.Surfaces;

/// <summary>
/// GL-free twin of the lava patches in test-fragment.glsl's <c>LavaLookup</c>: the lava pattern repeats every few
/// blocks, so over many blocks the lake runs cooler here and hotter there and carries more rock in one place than
/// another, or the repeat lines up into a grid from above. Whole plates and whole rocks change, never a wash: the
/// lava tile's alpha is not opacity but a key (<c>tools/generate-lava-texture.py</c> writes it) that names what a
/// texel belongs to and that thing's rank. A vein never changes.
/// </summary>
public static class LavaPatches
{
    /// <summary>The key of a vein texel.</summary>
    public const int Vein = 255;

    /// <summary>The first key of a bright plate, of a dark plate and of a rock; the rank counts up from it.</summary>
    public const int Bright = 160, Dark = 190, Rock = 220;

    /// <summary>How many key values a plate's and a rock's rank is spread over.</summary>
    public const int PlateSteps = 29, RockSteps = 34;

    /// <summary>Whether <paramref name="key"/> is one the generator writes: a vein, or a rank inside a band.</summary>
    public static bool IsKey(int key) => key == Vein || (key >= Bright && key <= Rock + RockSteps);

    /// <summary>Whether <paramref name="key"/> belongs to a rock (its body, its cracks and its glowing rim).</summary>
    public static bool IsRock(int key) => key >= Rock && key < Vein;

    /// <summary>How hot the lake runs at a point of the face's plane (one unit per block), 0..1 around 0.5.</summary>
    public static float Heat(Vector2 p)
    {
        var n = 0.65f * LavaPulse.ValueNoise(p * 0.085f + new Vector2(31.7f, 12.3f))
                + 0.35f * LavaPulse.ValueNoise(p * 0.21f + new Vector2(5.1f, 47.9f));
        return Math.Clamp((n - 0.5f) * 2.2f + 0.5f, 0f, 1f);
    }

    /// <summary>The share of the rocks that float at a point: all of them over most of the lake, fewer in a bare
    /// patch.</summary>
    public static float RockShare(Vector2 p)
    {
        var n = 0.6f * LavaPulse.ValueNoise(p * 0.12f + new Vector2(71.3f, 8.9f))
                + 0.4f * LavaPulse.ValueNoise(p * 0.29f + new Vector2(19.4f, 63.2f));
        return Math.Clamp(0.3f + (n - 0.2f) * 2.4f, 0f, 1f);
    }

    /// <summary>The palette steps a plate texel moves at <paramref name="heat"/>: -1 (a bright plate cooling to a
    /// dark one), +1 (a dark plate heating to a bright one) or 0. A vein and a rock never move.</summary>
    public static int Step(int key, float heat)
    {
        if (key < Bright || key >= Rock) return 0;
        if (key < Dark) return (key - Bright) / (float)PlateSteps > 0.3f + heat * 1.4f ? -1 : 0;
        return (key - Dark) / (float)PlateSteps < (heat - 0.5f) * 1.4f ? 1 : 0;
    }

    /// <summary>Whether the rock a texel of <paramref name="key"/> belongs to floats where <paramref name="share"/>
    /// of the rocks do (<see cref="RockShare"/>); a sunk one shows the melt.</summary>
    public static bool RockFloats(int key, float share) => (key - Rock) / (float)RockSteps <= share;
}
