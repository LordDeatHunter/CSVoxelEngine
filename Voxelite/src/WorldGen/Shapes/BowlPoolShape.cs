using System;

namespace VoxelEngine.WorldGen.Shapes;

/// <summary>
/// The tuning of one kind of <see cref="BowlPool"/> (a hot spring, a desert oil pool): how big its bowls roll, how ragged
/// and deep they are, how often a second bowl overlaps the first and how wide the bank that rises round the water is.
/// Plain numbers the feature's config hands in, so both kinds share one shape and one fit.
/// </summary>
/// <param name="MinRadius">The smallest nominal radius a bowl rolls or shrinks to.</param>
/// <param name="MaxRadius">The largest nominal radius a bowl rolls.</param>
/// <param name="SizeSkew">The power on the hashed unit that picks the radius: above 1, most bowls are small.</param>
/// <param name="Lobing">How far the <see cref="LobedOutline"/> pushes the rim in and out, a share of the radius.</param>
/// <param name="RimJitter">The per-column rim jitter, in blocks.</param>
/// <param name="DepthBase">The bowl's depth at its center before the radius adds to it.</param>
/// <param name="DepthPerRadius">The depth each block of radius adds.</param>
/// <param name="MaxDepth">The deepest a bowl's center goes.</param>
/// <param name="TwinChance">The share of sites with a second, overlapping bowl.</param>
/// <param name="TwinMinShare">The twin's smallest radius, a share of the main one's.</param>
/// <param name="TwinShareSpan">How much larger than <paramref name="TwinMinShare"/> the twin may roll.</param>
/// <param name="TwinMinOffset">The twin center's smallest offset, a share of the main radius.</param>
/// <param name="TwinOffsetSpan">How much farther than <paramref name="TwinMinOffset"/> it may roll.</param>
/// <param name="BankWidth">The bank's width round the water, in blocks, before the radius adds to it.</param>
/// <param name="BankPerRadius">The bank width each block of radius adds.</param>
/// <param name="BankSlope">How many blocks the bank rises per block past the water's edge.</param>
/// <param name="ShrinkStep">The share of its radius a site too steep for its bank tries again at.</param>
/// <param name="RimSalt">The salt of the rim jitter's hash.</param>
public readonly record struct BowlPoolShape(
    float MinRadius, float MaxRadius, float SizeSkew, float Lobing, float RimJitter,
    float DepthBase, float DepthPerRadius, float MaxDepth,
    float TwinChance, float TwinMinShare, float TwinShareSpan, float TwinMinOffset, float TwinOffsetSpan,
    int BankWidth, float BankPerRadius, float BankSlope, float ShrinkStep, int RimSalt)
{
    /// <summary>The farthest any footprint (water and bank) of this shape reaches from its center: a twin's bowl reaches
    /// under twice the main radius past it.</summary>
    public int MaxReach => (int)MathF.Ceiling(MaxRadius * (1f + Lobing) * 2f + RimJitter + BankWidth
                                              + MaxRadius * BankPerRadius) + 1;

    /// <summary>The nominal radius a site of <paramref name="hash"/> rolls, before any shrinking: most small, a few
    /// wide.</summary>
    public float RolledRadius(ulong hash) =>
        MinRadius + (MaxRadius - MinRadius) * MathF.Pow(SplitMix64.Unit(hash, 3), SizeSkew);
}
