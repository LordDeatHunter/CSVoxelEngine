using System;
using System.Collections.Generic;

namespace VoxelEngine.WorldGen.Passages;

/// <summary>A line across a mountain: its middle, its heading and how far off either foot lies, by the coarse grid.</summary>
internal readonly record struct PassageLine(float X, float Z, float DirX, float DirZ, float ToA, float ToB, float Score);

/// <summary>
/// The first, coarse half of a passage's verdict: the finished land of one cell and its surroundings on a grid of
/// <see cref="PassageConfig.ScanStep"/> blocks, and the lines across it that go from flat land over a mountain to flat land
/// of about the same level, the best first. A short way under much rock scores best, so the thin places of a mountain win;
/// a heart cell looks for a way of a rolled length instead.
/// </summary>
internal sealed class PassageScan
{
    private const int Step = PassageConfig.ScanStep;
    private const int Pad = PassageConfig.ScanReach / Step + 1;
    private const int Inner = PassageConfig.CellBlocks / Step + 1;
    private const int Margin = PassageConfig.CellMargin / Step;
    private const int Size = Inner + 2 * Pad + 1;

    private readonly float[] _heights = new float[Size * Size];
    private readonly float _originX;
    private readonly float _originZ;

    private PassageScan(int cellX, int cellZ)
    {
        _originX = (float)cellX * PassageConfig.CellBlocks - Pad * Step;
        _originZ = (float)cellZ * PassageConfig.CellBlocks - Pad * Step;
        Array.Fill(_heights, float.NaN);
    }

    // The land at a grid point, read when first asked: much of a cell lies too low for any line to cross it
    private float this[int i, int j]
    {
        get
        {
            ref var height = ref _heights[i * Size + j];
            if (float.IsNaN(height)) height = TerrainGenerator.LandHeightAt(_originX + i * Step, _originZ + j * Step);
            return height;
        }
    }

    /// <summary>The scan of cell (<paramref name="cellX"/>, <paramref name="cellZ"/>), or null where it has no mountain.</summary>
    internal static PassageScan? Of(int cellX, int cellZ) => HasMountain(cellX, cellZ) ? new PassageScan(cellX, cellZ) : null;

    /// <summary>The land at a world position of the cell, by the grid.</summary>
    internal float LandAt(float x, float z) => HeightAt((x - _originX) / Step, (z - _originZ) / Step);

    /// <summary>The lines worth judging in the cell, best first: over a mountain, or over a lone block too where
    /// <paramref name="lone"/>.</summary>
    internal List<PassageLine> Lines(ulong hash, bool lone)
    {
        var lines = new List<PassageLine>();
        var heart = SplitMix64.Unit(hash, 1) < PassageConfig.HeartShare;
        var wanted = MathUtils.Lerp(PassageConfig.HeartMinLength, PassageConfig.HeartMaxLength, SplitMix64.Unit(hash, 2));
        for (var i = Pad + Margin; i < Pad + Inner - Margin; i++)
        for (var j = Pad + Margin; j < Pad + Inner - Margin; j++)
        for (var k = 0; k < PassageConfig.Headings; k++)
        {
            var luck = SplitMix64.Unit(SplitMix64.Hash(i * Size + j, k, (int)hash), 0);
            var angle = (k + luck - 0.5f) * MathF.PI / PassageConfig.Headings;
            var (sin, cos) = MathF.SinCos(angle);
            if (!TryCross(i, j, cos, sin, out var toA, out var toB, out var peak, out var under)) continue;
            var host = HostOf(i, j, cos, sin, toA, toB);
            if (!lone && !host.IsMountain) continue;
            var length = heart ? 1.5f * MathF.Abs(under - wanted) : under;
            lines.Add(new PassageLine(_originX + i * Step, _originZ + j * Step, cos, sin, toA, toB,
                length - PassageConfig.PeakWorth * MathF.Min(peak, 70f) + PassageConfig.Luck * luck
                - PassageConfig.HostWorth * MathF.Min(host.Shorter, PassageConfig.HostRun)));
        }
        lines.Sort(static (a, b) => a.Score.CompareTo(b.Score));
        return lines;
    }

    // Whether the cell holds relief enough for a mountain, by a handful of heights
    private static bool HasMountain(int cellX, int cellZ)
    {
        var low = float.MaxValue;
        var high = float.MinValue;
        const int look = PassageConfig.LookStep;
        for (var x = 0; x <= PassageConfig.CellBlocks; x += look)
        for (var z = 0; z <= PassageConfig.CellBlocks; z += look)
        {
            var height = TerrainGenerator.LandHeightAt((float)cellX * PassageConfig.CellBlocks + x,
                (float)cellZ * PassageConfig.CellBlocks + z);
            low = MathF.Min(low, height);
            high = MathF.Max(high, height);
        }
        return high - low >= PassageConfig.MinRelief && high > WorldGenerationConfig.SeaLevel + PassageConfig.MinRelief;
    }

    // The shortest line through grid point (i, j) between two feet of about one level: both of them, how far the middle
    // stands over the higher one and how much of the way lies under rock enough to roof it
    private bool TryCross(int i, int j, float dirX, float dirZ, out float toA, out float toB, out float peak, out float under)
    {
        toA = toB = peak = under = 0f;
        var middle = this[i, j];
        if (middle < WorldGenerationConfig.SeaLevel + PassageConfig.MinPeak) return false;
        Span<(float To, float Level)> feetA = stackalloc (float, float)[MostFeet];
        Span<(float To, float Level)> feetB = stackalloc (float, float)[MostFeet];
        var a = Feet(i, j, -dirX, -dirZ, middle, feetA);
        if (a == 0) return false;
        var b = Feet(i, j, dirX, dirZ, middle, feetB);
        var level = 0f;
        foreach (var footA in feetA[..a])
        foreach (var footB in feetB[..b])
        {
            // The same crossing is found from every point along it: those near its middle speak for it
            if (MathF.Abs(footA.To - footB.To) > 2.5f * Step
                || MathF.Abs(footA.Level - footB.Level) > PassageConfig.MaxLevelGap
                || toA > 0f && footA.To + footB.To >= toA + toB) continue;
            (toA, toB, level) = (footA.To, footB.To, MathF.Max(footA.Level, footB.Level));
        }
        if (toA <= 0f) return false;
        peak = middle - level;
        const float roofed = PassageConfig.MinHeight + PassageConfig.MinRoof;
        for (var t = -toA; t <= toB; t += Step)
        {
            var over = HeightAt(i + dirX * t / Step, j + dirZ * t / Step) - level;
            if (over >= roofed) under += Step;
            // A valley in between would leave the way open to the sky
            else if (under > 0f && t < toB - PassageConfig.MaxApproach) return false;
        }
        return under >= PassageConfig.MinRoofed && under <= PassageConfig.MaxRoofed;
    }

    // How far the rock over a line runs on to its sides, for the smallest passage it could take
    private PassageHost HostOf(int i, int j, float dirX, float dirZ, float toA, float toB)
    {
        var x = _originX + i * Step;
        var z = _originZ + j * Step;
        var smallest = new MountainPassage(x, z, dirX, dirZ, -toA, -Step, Step, toB, LandAt(x - dirX * toA, z - dirZ * toA),
            LandAt(x + dirX * toB, z + dirZ * toB), PassageConfig.MinHalfWidth, PassageConfig.MinHeight, 0f, 0);
        return PassageHost.Of(smallest, LandAt);
    }

    private const int MostFeet = 5;

    // Every place on the way down from the middle where the ground levels out, a bench on the flank as well as the foot: how
    // far off it lies and its level
    private int Feet(int i, int j, float dirX, float dirZ, float middle, Span<(float To, float Level)> feet)
    {
        var count = 0;
        for (var distance = (float)Step; distance + 2 * Step <= PassageConfig.ScanReach && count < feet.Length; distance += Step)
        {
            var level = HeightAt(i + dirX * distance / Step, j + dirZ * distance / Step);
            if (middle - level < PassageConfig.MinPeak || level <= WorldGenerationConfig.SeaLevel) continue;
            var next = HeightAt(i + dirX * (distance / Step + 1f), j + dirZ * (distance / Step + 1f));
            var after = HeightAt(i + dirX * (distance / Step + 2f), j + dirZ * (distance / Step + 2f));
            if (MathF.Abs(level - next) < 4f && MathF.Abs(level - after) < 6f) feet[count++] = (distance, level);
        }
        return count;
    }

    // The land at a fractional grid point
    private float HeightAt(float i, float j)
    {
        var x = Math.Clamp((int)i, 0, Size - 2);
        var z = Math.Clamp((int)j, 0, Size - 2);
        return MathUtils.LerpUnclamped(MathUtils.LerpUnclamped(this[x, z], this[x, z + 1], j - z),
            MathUtils.LerpUnclamped(this[x + 1, z], this[x + 1, z + 1], j - z), i - x);
    }
}
