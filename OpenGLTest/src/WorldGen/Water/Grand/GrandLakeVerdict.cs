using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Ranges;
using VoxelEngine.WorldGen.Volcanoes;
using VoxelEngine.WorldGen.Water.Shores;

namespace VoxelEngine.WorldGen.Water.Grand;

/// <summary>
/// Where a cell's grand lake lies, if anywhere: of a few lays (an angle and a shifted center) that keep to ground holding
/// open water and off the volcanoes, landmarks and mountain ranges, the one between the highest flanks, with its shore
/// forms laid out along both sides. Reads the climate, the relief land and those sites' verdicts, none of which reads a
/// grand lake, so it never recurses.
/// </summary>
internal static class GrandLakeVerdict
{
    internal static GrandLakeSite? Build((int X, int Z) cell)
    {
        if (!TryRoll(cell.X, cell.Z, out var hash, out _, out _)) return null;
        var lays = new List<(GrandLakeSite Site, float Score)>();
        for (int t = 0, tried = 0; t < GrandLakeConfig.LayRolls && tried < GrandLakeConfig.Lays; t++)
        {
            var lay = Lay(hash, t, cell);
            if (!WindingLakes.HoldsWater(lay.Line.X, lay.Line.Z, frozen: true)) continue;
            tried++;
            if (Trim(lay, GrandLakeConfig.SampleSpacing, (line, u, width) => HoldsAcross(line, u, width, cell)) is { } held
                && ClearsSpawn(held))
                lays.Add((held, FlankScore(held)));
        }

        // The landmarks last, and only for the best lays: their verdicts are the dear ones. What room they leave decides
        lays.Sort(static (a, b) => b.Score.CompareTo(a.Score));
        GrandLakeSite? best = null;
        var bestScore = float.NegativeInfinity;
        for (var k = 0; k < Math.Min(lays.Count, GrandLakeConfig.LandmarkTries); k++)
        {
            // Best first: the ones left score less even uncut
            if (lays[k].Score < bestScore) break;
            if (Trim(lays[k].Site, 2f * GrandLakeConfig.SampleSpacing, static (line, u, width) =>
                {
                    var (x, z) = At(line, u, 0f);
                    return !MeetsLandmark(x, z, width);
                }) is not { } site) continue;
            var score = FlankScore(site);
            if (score <= bestScore) continue;
            best = site;
            bestScore = score;
        }
        return best is null ? null : best with { Shores = LayShores(best, hash, cell) };
    }

    /// <summary>Whether cell (<paramref name="gx"/>, <paramref name="gz"/>) rolls a lake, and the cell's middle.</summary>
    internal static bool TryRoll(int gx, int gz, out ulong hash, out float x, out float z)
    {
        const int cellBlocks = GrandLakeConfig.CellBlocks;
        (x, z) = ((gx + 0.5f) * cellBlocks, (gz + 0.5f) * cellBlocks);
        return TerrainSites.TryRoll(gx, gz, cellBlocks, 0x47524E44 /* "GRND" */, GrandLakeConfig.Chance, 1f, out hash,
            out _, out _, out _);
    }

    /// <summary>The farthest from its cell's middle a lake can change a column: its water never leaves the cell.</summary>
    internal const float CellReach = 0.70711f * GrandLakeConfig.CellBlocks + GrandLakeConfig.WallReach;

    // From the line's center: the line and its bends, the widest water, and the valley's sides past it or past a bay
    private static float LineReach(float halfLength) =>
        halfLength + GrandLakeConfig.Bend1Max * GrandLakeConfig.Wave1Max + GrandLakeConfig.Bend2Max * GrandLakeConfig.Wave2Max
        + GrandLakeConfig.MaxHalfWidth * (1f + GrandLakeConfig.WidthVariation) + GrandLakeConfig.RaggedBlocks
        + BayReach + GrandLakeConfig.WallReach;

    // The farthest an inlet runs past the shore it is set at
    private const float BayReach = 1.4f * GrandLakeConfig.MaxHalfWidth;

    // Lay `t` of a cell's lake: anywhere in the cell, at any angle, at its full length
    private static GrandLakeSite Lay(ulong hash, int t, (int X, int Z) cell)
    {
        var lay = SplitMix64.Mix(hash + (ulong)(t + 1));
        var (sin, cos) = MathF.SinCos(SplitMix64.Unit(lay, 0) * MathF.Tau);
        const float halfLength = GrandLakeConfig.MaxHalfLength;
        var wave1 = MathUtils.Lerp(GrandLakeConfig.Wave1Min, GrandLakeConfig.Wave1Max, SplitMix64.Unit(hash, 5));
        var wave2 = MathUtils.Lerp(GrandLakeConfig.Wave2Min, GrandLakeConfig.Wave2Max, SplitMix64.Unit(hash, 6));
        var line = new LakeReach(
            (cell.X + SplitMix64.Unit(lay, 1)) * GrandLakeConfig.CellBlocks,
            (cell.Z + SplitMix64.Unit(lay, 2)) * GrandLakeConfig.CellBlocks, cos, sin, halfLength,
            MathUtils.Lerp(GrandLakeConfig.MinHalfWidth, GrandLakeConfig.MaxHalfWidth, SplitMix64.Unit(hash, 7)),
            MathF.Tau / wave1,
            wave1 * MathUtils.Lerp(GrandLakeConfig.Bend1Min, GrandLakeConfig.Bend1Max, SplitMix64.Unit(hash, 8)),
            SplitMix64.Unit(hash, 9) * MathF.Tau, MathF.Tau / wave2,
            wave2 * MathUtils.Lerp(GrandLakeConfig.Bend2Min, GrandLakeConfig.Bend2Max, SplitMix64.Unit(hash, 10)),
            SplitMix64.Unit(hash, 11) * MathF.Tau, SplitMix64.Unit(hash, 12) * 100000f);
        return new GrandLakeSite(line,
            MathUtils.Lerp(GrandLakeConfig.MinDepth, GrandLakeConfig.MaxDepth, SplitMix64.Unit(hash, 13)),
            LineReach(halfLength), ShoreForms.None);
    }

    // The water, its bays and the valley's sides all stay out of the spawn clearing
    private static bool ClearsSpawn(GrandLakeSite site) => site.Line.Distance(0f, 0f, out _) - site.MaxHalfWidth
        >= GrandLakeConfig.SpawnClear + BayReach + GrandLakeConfig.WallReach;

    // The lay cut to the longest stretch of its line that `holds` all along, asked every `step` blocks of it with the
    // lake's widest half-width, or null when that is too short
    private static GrandLakeSite? Trim(GrandLakeSite site, float step, Func<LakeReach, float, float, bool> holds)
    {
        var line = site.Line;
        var width = site.MaxHalfWidth;
        var (from, start, end) = (-line.HalfLength - width, 0f, float.NegativeInfinity);
        for (var u = from; u <= line.HalfLength + width; u += step)
        {
            if (holds(line, u, width))
            {
                if (u - from > end - start) (start, end) = (from, u);
                continue;
            }
            from = u + step;
        }
        // The round ends stand inside the stretch too
        var half = (end - start) / 2f - width;
        if (half < GrandLakeConfig.MinHalfLength) return null;
        var middle = (start + end) / 2f;
        return site with
        {
            Line = line with
            {
                X = line.X + line.DirX * middle, Z = line.Z + line.DirZ * middle, HalfLength = half,
                Phase1 = line.Phase1 + line.K1 * middle, Phase2 = line.Phase2 + line.K2 * middle,
            },
            Reach = LineReach(half),
        };
    }

    // Whether the water and both shores at `u` lie in the cell, on ground the climate lets hold water
    private static bool HoldsAcross(in LakeReach line, float u, float width, (int X, int Z) cell)
    {
        for (var side = -1; side <= 1; side++)
        {
            var (x, z) = At(line, u, side * width);
            if (!InCell(x, z, cell) || !WindingLakes.HoldsWater(x, z, frozen: true)) return false;
        }
        return true;
    }

    private static bool InCell(float x, float z, (int X, int Z) cell) =>
        x >= cell.X * GrandLakeConfig.CellBlocks && x < (cell.X + 1) * GrandLakeConfig.CellBlocks
        && z >= cell.Z * GrandLakeConfig.CellBlocks && z < (cell.Z + 1) * GrandLakeConfig.CellBlocks;

    // Whether water this wide round (x, z) meets a volcano's cone, a range's body or the heart of a massif or lone peak
    private static bool MeetsLandmark(float x, float z, float width) =>
        VolcanoSites.IntersectsConeDisc(x, z, width + GrandLakeConfig.FlankReach)
        || RangeSites.IsNear(x, z, width + GrandLakeConfig.GuardBlocks * 2f)
        || MeetsSite(x, z, width, WorldGenerationConfig.MassifCellBlocks, WorldGenerationConfig.MassifMaxRadius, true)
        || MeetsSite(x, z, width, WorldGenerationConfig.PeakCellBlocks, WorldGenerationConfig.PeakMaxRadius, false);

    // The lake may cut into a landmark's foot, which then falls straight into the water, but not reach its upper half
    private static bool MeetsSite(float x, float z, float width, int cellBlocks, float maxRadius, bool massif)
    {
        TerrainSites.CellRange(x, cellBlocks, width + maxRadius, out var minX, out var maxX);
        TerrainSites.CellRange(z, cellBlocks, width + maxRadius, out var minZ, out var maxZ);
        for (var gx = minX; gx <= maxX; gx++)
        for (var gz = minZ; gz <= maxZ; gz++)
        {
            var site = massif ? TerrainPeaks.MassifSiteAt(gx, gz) : TerrainPeaks.PeakSiteAt(gx, gz);
            if (!site.Exists) continue;
            var touch = width + 0.6f * site.Radius;
            var (dx, dz) = (site.CenterX - x, site.CenterZ - z);
            if (dx * dx + dz * dz < touch * touch) return true;
        }
        return false;
    }

    // The mean height a little past both shores, on the land without the mountain ranges, whose verdicts are dear, for a
    // longer lake a little more, and for one that would freeze over much less
    private static float FlankScore(GrandLakeSite site)
    {
        var sum = 0f;
        var count = 0;
        for (var u = -site.Line.HalfLength; u <= site.Line.HalfLength; u += 2f * GrandLakeConfig.SampleSpacing)
            for (var side = -1; side <= 1; side += 2)
            {
                var (x, z) = At(site.Line, u, side * (site.MaxHalfWidth + 0.5f * GrandLakeConfig.WallCrest));
                sum += TerrainGenerator.WildFreeLandHeight(x, z);
                if (BiomeClassifier.ColdWeight(x, z) >= WorldGenerationConfig.SnowColdThreshold) sum -= GrandLakeConfig.FrozenPenalty;
                count++;
            }
        return sum / count + GrandLakeConfig.LengthScore * site.Line.HalfLength;
    }

    // The point `side` blocks off the line at `u` along it, square to the lake's heading; past an end, straight on
    private static (float X, float Z) At(in LakeReach line, float u, float side)
    {
        var along = Math.Clamp(u, -line.HalfLength, line.HalfLength);
        var (x, z) = line.PointAt(along);
        return (x + line.DirX * (u - along) - line.DirZ * side, z + line.DirZ * (u - along) + line.DirX * side);
    }

    // One slot after another along each shore. The two slots nearest the middle of one shore always hold the knob and the
    // headland beside it, so no grand lake goes without the pair and the bay between them
    private static ShoreForms LayShores(GrandLakeSite site, ulong hash, (int X, int Z) cell)
    {
        if (!GrandLakeConfig.ShoreFormsEnabled) return ShoreForms.None;
        var forms = new List<ShoreForm>();
        var pairSide = SplitMix64.Unit(hash, 14) < 0.5f ? -1 : 1;
        for (var side = -1; side <= 1; side += 2)
        {
            var slot = SplitMix64.Mix(hash + (ulong)(side + 2));
            var before = ShoreFormKind.Calm;
            var pair = side == pairSide ? 0 : 2;
            var u = -0.92f * site.Line.HalfLength;
            while (u < 0.92f * site.Line.HalfLength)
            {
                var kind = ShoreFormLayout.KindOf(slot, before);
                if (pair < 2 && u > -0.2f * site.Line.HalfLength)
                    kind = pair++ == 0 ? ShoreFormKind.Knob : ShoreFormKind.Headland;
                var own = new List<ShoreForm>();
                ShoreFormLayout.Add(own, kind, slot, AnchorAt(site, u, side, slot), 1f);
                // A bay or an inlet needs ground that holds water too
                if (own.TrueForAll(f => f.IsLand || HoldsBay(f, cell))) forms.AddRange(own);
                before = kind;
                u += MathUtils.Lerp(GrandLakeConfig.SlotMin, GrandLakeConfig.SlotMax, SplitMix64.Unit(slot, 20));
                slot = SplitMix64.Mix(slot);
            }
        }
        return new ShoreForms([.. forms]);
    }

    private static ShoreFormLayout.Anchor AnchorAt(GrandLakeSite site, float u, int side, ulong slot)
    {
        var slope = site.Line.Slope(u);
        var length = MathF.Sqrt(1f + slope * slope);
        // Square to the line itself, toward the given side
        var alongX = (site.Line.DirX - site.Line.DirZ * slope) / length;
        var alongZ = (site.Line.DirZ + site.Line.DirX * slope) / length;
        var (nx, nz) = (-alongZ * side, alongX * side);
        var (x, z) = site.Line.PointAt(u);
        var width = site.HalfWidthAt(u);
        return new ShoreFormLayout.Anchor(x + nx * width, z + nz * width, -nx, -nz,
            width * MathUtils.Lerp(GrandLakeConfig.ReachMin, GrandLakeConfig.ReachMax, SplitMix64.Unit(slot, 21)) / 0.85f);
    }

    private static bool HoldsBay(ShoreForm form, (int X, int Z) cell)
    {
        foreach (var node in form.Nodes)
            if (!InCell(node.X, node.Z, cell) || !WindingLakes.HoldsWater(node.X, node.Z, frozen: true) || MeetsLandmark(node.X, node.Z, node.Radius)) return false;
        return true;
    }
}
