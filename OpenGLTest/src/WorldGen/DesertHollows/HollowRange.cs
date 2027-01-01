using System;
using VoxelEngine.WorldGen.Caves;

namespace VoxelEngine.WorldGen.DesertHollows;

/// <summary>
/// The raised rim some desert hollows have: a small rocky range that stands up out of the desert round the basin. It climbs
/// from the basin's wall to an uneven crest and falls to the plain in a long slope with a gradual foot, stepped by its beds and
/// cut by gullies, and passes part it into separate stretches, the lowest of them where the way out crosses. A pure value of
/// the seed and the site.
/// </summary>
internal sealed class HollowRange
{
    private readonly float _height, _crest;
    private readonly HollowPass[] _passes;

    internal HollowRange(ulong hash, float wayAngle)
    {
        var random = new SplitMix64(SplitMix64.Mix(hash ^ DesertHollowConfig.RangeSalt));
        _height = random.NextFloat(DesertHollowConfig.MinRangeHeight, DesertHollowConfig.MaxRangeHeight);
        _crest = random.NextFloat(DesertHollowConfig.MinCrestBlocks, DesertHollowConfig.MaxCrestBlocks);
        Width = _crest + DesertHollowConfig.RangeRun * _height;
        _passes = new HollowPass[1 + DesertHollowConfig.MinSaddles
                                   + random.NextInt(DesertHollowConfig.MaxSaddles - DesertHollowConfig.MinSaddles + 1)];
        _passes[0] = new HollowPass(wayAngle, DesertHollowConfig.PassHalf, DesertHollowConfig.PassHeight);
        for (var i = 1; i < _passes.Length; i++)
            _passes[i] = new HollowPass(wayAngle + MathF.Tau * (i + random.NextFloat(-0.25f, 0.25f)) / _passes.Length,
                random.NextFloat(2f, 9f), random.NextFloat(DesertHollowConfig.PassHeight, DesertHollowConfig.MaxSaddleHeight));
    }

    /// <summary>The widest any range is, from the basin's outline to its foot.</summary>
    internal static float MaxWidth =>
        DesertHollowConfig.MaxCrestBlocks + DesertHollowConfig.RangeRun * DesertHollowConfig.MaxRangeHeight;

    /// <summary>Blocks from the basin's outline to the foot.</summary>
    internal float Width { get; }

    /// <summary>Rows the range stands over the plain at column (x, z), offset (dx, dz) from the middle and
    /// <paramref name="outside"/> blocks out from the basin's outline.</summary>
    internal float HeightAt(int x, int z, float dx, float dz, float outside)
    {
        if (outside >= Width) return 0f;
        // The crest is rounded and the long slope hollows out toward its foot
        var fall = 1f - MathUtils.InverseLerp(_crest, Width, outside);
        var profile = outside < _crest
            ? MathUtils.Lerp(DesertHollowConfig.WallShare, 1f, MathUtils.SmoothStep(-4f, _crest, outside))
            : 0.5f * (MathUtils.SmoothStep(fall) + fall * MathF.Sqrt(fall));
        var summits = MathUtils.Lerp(DesertHollowConfig.LowSummit, 1f, MathUtils.SmoothStep(0.2f, 0.75f,
            ValueLattice.Sample(x, 0f, z, DesertHollowConfig.SummitSpacing, DesertHollowConfig.RangeSalt)));
        var gully = 1f - MathF.Abs(2f * ValueLattice.Sample(x, 9f, z, DesertHollowConfig.GullySpacing,
            DesertHollowConfig.RangeSalt) - 1f);
        var height = _height * profile * summits
                     * (1f - DesertHollowConfig.GullyShare * gully * gully * MathUtils.SmoothStep(0f, _crest, outside));
        foreach (var pass in _passes) height *= pass.ShareAt(dx, dz);

        // Beds that stand out as steps, worn round where they are low
        var beds = height / DesertHollowConfig.BedStep;
        var step = MathF.Floor(beds);
        var stepped = (step + MathUtils.SmoothStep(0.5f, 1f, beds - step)) * DesertHollowConfig.BedStep;
        return MathUtils.Lerp(height, stepped, DesertHollowConfig.BedShare * MathUtils.SmoothStep(1f, 7f, height));
    }
}
