using System;

namespace VoxelEngine.WorldGen.Trees;

/// <summary>
/// The compiled <c>growth.tiers</c> of a species grown by the <c>tiered</c> logic (a spruce): a
/// straight trunk with irregular whorls ("tiers") of short horizontal arms tapering to a bare spike
/// top, the longest arms drooping at their tips. Every choice it makes
/// is a pure hash of the tree's key (<see cref="KeyOf"/>: the root cell and the tree's energy), the
/// tier height, the arm's side and its cell, never a random draw, so every pulse of one tree, a
/// tree rebuilt from the world and the sapling clock all see the same tiers. Immutable.
/// </summary>
public sealed class TreeTiers
{
    /// <summary>Fewest trunk cells from one tier to the next (at least 1).</summary>
    public required int GapMin { get; init; }

    /// <summary>Most trunk cells from one tier to the next.</summary>
    public required int GapMax { get; init; }

    /// <summary>Fewest arms a tier carries (1..4).</summary>
    public required int ArmsMin { get; init; }

    /// <summary>Most arms a tier carries (1..4).</summary>
    public required int ArmsMax { get; init; }

    /// <summary>Longest arm in blocks.</summary>
    public required int MaxArm { get; init; }

    /// <summary>The lowest tier's arm length per block of tree energy, before <see cref="MaxArm"/> caps it.</summary>
    public required float Spread { get; init; }

    /// <summary>The chance an arm cell sprouts a one-block twig to one side.</summary>
    public required float TwigChance { get; init; }

    /// <summary>The share of the signal energy a tree may lose to its per-tree roll.</summary>
    public required float HeightVariation { get; init; }

    /// <summary>Fewest rows at the top of the trunk that carry no arm (the bare leader).</summary>
    public required int SpikeMin { get; init; }

    /// <summary>Most rows at the top of the trunk that carry no arm.</summary>
    public required int SpikeMax { get; init; }

    /// <summary>The shortest arm whose last cell droops one block below the tier, or 0 when no arm droops.</summary>
    public required int DroopLength { get; init; }

    // Salts that keep the hashed choices independent of each other
    private const int GapSalt = 1, CountSalt = 2, OrderSalt = 3, LengthSalt = 4, TwigSalt = 5, SpikeSalt = 6;

    /// <summary>The hash key of the tree rooted at the cell growing with <paramref name="energy"/>. The energy is a
    /// per-tree roll of the world seed, so the same root grows different tiers in different worlds.</summary>
    public static ulong KeyOf(int rootX, int rootY, int rootZ, int energy) =>
        SplitMix64.Mix(SplitMix64.Hash(rootX, rootZ, rootY) + (ulong)(uint)energy * 0x9E3779B97F4A7C15UL);

    /// <summary>Whether the trunk carries a tier at <paramref name="height"/> over the root: the first tier stands at
    /// <paramref name="lowest"/> and each next one <see cref="GapMin"/>..<see cref="GapMax"/> cells over the last.</summary>
    public bool IsTier(ulong key, int lowest, int height)
    {
        var t = lowest;
        while (t < height)
            t += GapMin + Pick(key, GapSalt, t, GapMax - GapMin + 1);
        return t == height;
    }

    /// <summary>The sides (bits by <see cref="TreeDirections"/> index) the tier at <paramref name="height"/> grows arms
    /// on: <see cref="ArmsMin"/>..<see cref="ArmsMax"/> of the four, in a hashed order.</summary>
    public int ArmMask(ulong key, int height)
    {
        var count = ArmsMin + Pick(key, CountSalt, height, ArmsMax - ArmsMin + 1);
        Span<int> sides = [0, 1, 2, 3];
        // A Fisher-Yates shuffle of the four sides from one hash
        var h = SplitMix64.Mix(key + (ulong)(OrderSalt * 1_000_003 + height));
        for (var i = 3; i > 0; i--)
        {
            var j = (int)(h % (ulong)(i + 1));
            h /= (ulong)(i + 1);
            (sides[i], sides[j]) = (sides[j], sides[i]);
        }
        var mask = 0;
        for (var i = 0; i < count; i++)
            mask |= 1 << sides[i];
        return mask;
    }

    /// <summary>The rows at the top of a tree's trunk that carry no arm: <see cref="SpikeMin"/>..<see cref="SpikeMax"/>,
    /// hashed per tree.</summary>
    public int SpikeOf(ulong key) => SpikeMin + Pick(key, SpikeSalt, 0, SpikeMax - SpikeMin + 1);

    /// <summary>
    /// How far the arm of the tier at <paramref name="height"/> toward <paramref name="side"/> reaches from the trunk
    /// on a tree of <paramref name="energy"/> whose tiers start at <paramref name="lowest"/>: the tree's widest reach
    /// (<see cref="Spread"/> per block of energy, at most <see cref="MaxArm"/>) at the lowest tier, shrinking in
    /// step with the height to a single block under the spike (<see cref="SpikeOf"/>), rounded, and one block
    /// shorter on a hashed half of the arms, at least 1. 0 in the spike: the side grows no arm there, so the tree is
    /// a cone with a bare leader and no two tiers match.
    /// </summary>
    public int ArmLength(ulong key, int energy, int lowest, int height, int side)
    {
        var top = energy - SpikeOf(key);
        if (height >= top)
            return 0;
        var widest = MathF.Min(MaxArm, energy * Spread);
        var share = Math.Clamp((float)(top - height) / Math.Max(1, top - lowest), 0f, 1f);
        var length = (int)(widest * share + 0.5f) - Pick(key, LengthSalt, height * 4 + side, 2);
        return Math.Max(1, length);
    }

    /// <summary>Whether an arm <paramref name="length"/> blocks long droops: its last cell hangs one block below the
    /// tier (<see cref="DroopLength"/>), so the long low arms sag and the short upper ones stay level.</summary>
    public bool Droops(int length) => DroopLength > 0 && length >= DroopLength;

    /// <summary>The side the arm cell <paramref name="run"/> blocks out (toward <paramref name="side"/>) of the tier at
    /// <paramref name="height"/> sprouts its one-block twig toward, or -1: one of the two sides square to the arm, with
    /// <see cref="TwigChance"/>.</summary>
    public int TwigSide(ulong key, int height, int side, int run)
    {
        var h = SplitMix64.Mix(key + (ulong)(TwigSalt * 1_000_003 + (height * 4 + side) * 16 + run));
        if ((h >> 40) * (1f / (1 << 24)) >= TwigChance)
            return -1;
        // Sides 0/1 run along Z and 2/3 along X; a twig leaves square to the arm
        var across = side < 2 ? 2 : 0;
        return across + (int)(h & 1);
    }

    // A hashed 0..count-1 for one choice
    private static int Pick(ulong key, int salt, int value, int count) =>
        count <= 1 ? 0 : (int)(SplitMix64.Mix(key + (ulong)(salt * 1_000_003 + value)) % (ulong)count);
}
