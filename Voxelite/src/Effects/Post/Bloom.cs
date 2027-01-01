using System;
using System.Numerics;

namespace VoxelEngine.Effects.Post;

/// <summary>
/// The C# twin of the bloom chain (<c>BloomRenderer</c>, <c>bloom-down-fragment.glsl</c>,
/// <c>bloom-up-fragment.glsl</c>): how many mips the chain has, the Karis weighting of the first
/// downsample, the 9-tap tent the upsample spreads with and the weight the finished chain is added
/// back onto the scene with. Bloom reads only the glow buffer, which only emissive texels write, so
/// nothing here ever thresholds the scene's own brightness.
/// </summary>
public static class Bloom
{
    /// <summary>The upsample's 3x3 tent, row by row: corners 1, edges 2, center 4, over 16.</summary>
    public static ReadOnlySpan<float> TentWeights =>
    [
        1f / 16f, 2f / 16f, 1f / 16f,
        2f / 16f, 4f / 16f, 2f / 16f,
        1f / 16f, 2f / 16f, 1f / 16f,
    ];

    /// <summary>
    /// How many mips the chain has for a viewport of <paramref name="width"/> by <paramref name="height"/>:
    /// the first is half the viewport, each next one half the last, stopping before the smaller side
    /// drops under <paramref name="minPixels"/> and never past <paramref name="maxMips"/>. 0 for a
    /// viewport too small for even one mip.
    /// </summary>
    public static int MipCount(int width, int height, int maxMips, int minPixels)
    {
        var side = Math.Min(width, height) / 2;
        var count = 0;
        while (count < maxMips && side >= minPixels)
        {
            count++;
            side /= 2;
        }
        return count;
    }

    /// <summary>The size of mip <paramref name="level"/> (0 = half the viewport), at least 1 pixel a side.</summary>
    public static (int Width, int Height) MipSize(int width, int height, int level) =>
        (Math.Max(1, width >> (level + 1)), Math.Max(1, height >> (level + 1)));

    /// <summary>Rec. 709 luma, the brightness the Karis weight reads.</summary>
    public static float Luma(Vector3 c) => Vector3.Dot(c, new Vector3(0.2126f, 0.7152f, 0.0722f));

    /// <summary>
    /// The Karis weight of one tap group's average: 1 / (1 + luma). The first downsample averages its
    /// groups with these weights, so a single over-bright texel (a far torch flame one pixel wide) cannot
    /// flicker the whole halo as it crawls between pixels.
    /// </summary>
    public static float KarisWeight(Vector3 groupAverage) => 1f / (1f + Luma(groupAverage));

    /// <summary>
    /// Karis-weighted average of tap group averages, each with its own share of the kernel
    /// (<paramref name="shares"/>, summing to 1). Bounded by the brightest group, and never more than
    /// <c>1 / min share</c> even for an unbounded single group.
    /// </summary>
    public static Vector3 KarisAverage(ReadOnlySpan<Vector3> groups, ReadOnlySpan<float> shares)
    {
        var sum = Vector3.Zero;
        var weight = 0f;
        for (var i = 0; i < groups.Length; i++)
        {
            var w = shares[i] * KarisWeight(groups[i]);
            sum += groups[i] * w;
            weight += w;
        }
        return weight > 0f ? sum / weight : Vector3.Zero;
    }

    /// <summary>
    /// The weight the finished chain is added onto the scene with. Every level adds the whole glow back
    /// (each mip carries the full glow, only blurrier), so mip 0 ends up holding about <paramref name="mipCount"/>
    /// times the glow; dividing by the count keeps the setting's strength the same however many mips a
    /// viewport gets. 0 for no mips or no strength, which is the pass switched off.
    /// </summary>
    public static float CompositeWeight(float strength, int mipCount) =>
        mipCount <= 0 || strength <= 0f ? 0f : strength / mipCount;

    /// <summary>The scene after the bloom is added: <c>scene + chain * CompositeWeight</c>.</summary>
    public static Vector3 Composite(Vector3 scene, Vector3 chain, float strength, int mipCount) =>
        scene + chain * CompositeWeight(strength, mipCount);
}
