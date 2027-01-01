using System;

namespace VoxelEngine.WorldGen.Uplands;

/// <summary>
/// One accepted earth pillar (<see cref="EarthPillars"/>): its center column, the ground it stands on
/// (<see cref="BaseY"/>), its height above that ground and base radius, and the hash its other rolls (lean,
/// stretch, taper, ledges, strata, alcove) are read from. Immutable and a pure function of its cell and
/// the seed, so it is safe in the verdict cache. <c>default</c> is "no pillar".
/// </summary>
internal readonly record struct PillarSite(bool Exists, ulong Hash, int CenterX, int CenterZ, int BaseY, int Height,
    float Radius)
{
    /// <summary>The highest y of the pillar's own top block.</summary>
    internal int Top => BaseY + Height;

    /// <summary>
    /// The pillar top over column (x, z), or <see cref="int.MinValue"/> when the column is outside it: the
    /// highest level h (0..<see cref="Height"/>) whose cross-section covers the column. A cross-section is a
    /// turned, stretched ellipse whose radius tapers from <see cref="Radius"/> at the ground to under a block
    /// at the top, wobbling per ledge, and whose center drifts along the lean as it climbs, so a pillar is a
    /// leaning, stepped spire and its point is a single column.
    /// </summary>
    internal int TopAt(int x, int z)
    {
        if (!Exists) return int.MinValue;
        var heading = SplitMix64.Unit(Hash, 5) * MathF.Tau;
        var lean = SplitMix64.Unit(Hash, 6) * UplandsConfig.EarthPillarMaxLean;
        // Whole blocks, so the top level's center sits on a column and the point is exactly that one column
        var leanX = MathF.Round(MathF.Cos(heading) * lean);
        var leanZ = MathF.Round(MathF.Sin(heading) * lean);
        var turn = SplitMix64.Unit(Hash, 7) * MathF.PI;
        var cos = MathF.Cos(turn);
        var sin = MathF.Sin(turn);
        var stretch = MathUtils.Lerp(1f, UplandsConfig.EarthPillarMaxStretch, SplitMix64.Unit(Hash, 8));
        var taper = MathUtils.Lerp(UplandsConfig.EarthPillarMinTaper, UplandsConfig.EarthPillarMaxTaper,
            SplitMix64.Unit(Hash, 9));

        for (var h = Height; h >= 0; h--)
        {
            var t = (float)h / Height;
            // The column's offset from this level's center, in the ellipse's frame
            var dx = x - (CenterX + leanX * t);
            var dz = z - (CenterZ + leanZ * t);
            var along = dx * cos + dz * sin;
            var across = (dz * cos - dx * sin) * stretch;
            var radius = LevelRadius(h, t, taper);
            if (along * along + across * across <= radius * radius) return BaseY + h;
        }
        return int.MinValue;
    }

    // The cross-section radius at level h (t = h / Height): the taper, a per-ledge wobble, and at least half
    // a block so the center column always reaches the point
    private float LevelRadius(int h, float t, float taper)
    {
        var ledge = h / UplandsConfig.EarthPillarLedgeBlocks;
        var wobble = 1f + UplandsConfig.EarthPillarLedgeWobble * (SplitMix64.Unit(Hash, 32 + ledge) - 0.5f);
        return MathF.Max(0.5f, Radius * MathF.Pow(1f - t, taper) * wobble + 0.5f);
    }

    /// <summary>
    /// Whether the pillar's dirt at (x, y, z) is a stone stratum instead: bands
    /// <see cref="UplandsConfig.EarthPillarMinBand"/>..<see cref="UplandsConfig.EarthPillarMaxBand"/> tall
    /// alternate dirt and stone up from the ground, each column's band edge jittered a block, a stone band
    /// covering a column only by <see cref="UplandsConfig.EarthPillarStoneCover"/> chance, and the top
    /// <see cref="UplandsConfig.EarthPillarTopDirt"/> blocks always dirt.
    /// </summary>
    internal bool IsStone(int x, int y, int z)
    {
        if (y > Top - UplandsConfig.EarthPillarTopDirt) return false;
        var band = UplandsConfig.EarthPillarMinBand + (int)(SplitMix64.Unit(Hash, 10)
            * (UplandsConfig.EarthPillarMaxBand - UplandsConfig.EarthPillarMinBand + 1));
        var phase = (int)(SplitMix64.Unit(Hash, 11) * band * 2);
        var column = SplitMix64.Hash(x, z, (int)Hash);
        var jitter = (int)(SplitMix64.Unit(column, 0) * 3f) - 1;
        var level = y - BaseY + phase + jitter + band * 4;
        if (level < 0) return false;
        var index = level / band;
        if ((index & 1) == 0) return false;
        return SplitMix64.Unit(column, 1 + index) < UplandsConfig.EarthPillarStoneCover;
    }

    /// <summary>Whether this pillar rolls a cobwebbed alcove (its fit is judged by <see cref="EarthPillarStamp"/>).</summary>
    internal bool RollsAlcove =>
        Exists && Radius >= UplandsConfig.EarthPillarAlcoveMinRadius
               && SplitMix64.Unit(Hash, 12) < UplandsConfig.EarthPillarAlcoveChance;

    /// <summary>The alcove's outward direction, one of the four cardinals (dx, dz).</summary>
    internal (int Dx, int Dz) AlcoveDirection => ((int)(SplitMix64.Unit(Hash, 13) * 4f) & 3) switch
    {
        0 => (0, -1),
        1 => (0, 1),
        2 => (-1, 0),
        _ => (1, 0),
    };
}
