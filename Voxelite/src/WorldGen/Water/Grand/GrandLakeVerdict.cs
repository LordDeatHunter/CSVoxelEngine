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
        var others = IsSecond(cell.X) ? new Lazy<List<GrandLakeSite>>(() => FirstGridLakes(cell)) : null;
        var t = 0;
        // Further rounds only for a cell whose lays so far all failed
        for (var round = 0; round < GrandLakeConfig.Rounds; round++)
            if (BestLay(hash, ref t, cell, others) is { } best)
                return best with { Shores = LayShores(best, hash, cell) };
        return null;
    }

    // The best of the next Lays lays from roll `t` on, clear of every landmark and of the `others`
    private static GrandLakeSite? BestLay(ulong hash, ref int t, (int X, int Z) cell, Lazy<List<GrandLakeSite>>? others)
    {
        var lays = new List<(GrandLakeSite Site, float Score)>();
        var last = t + GrandLakeConfig.LayRolls;
        for (var tried = 0; t < last && tried < GrandLakeConfig.Lays; t++)
        {
            var lay = Lay(hash, t, cell);
            if (!WindingLakes.HoldsWater(lay.Line.X, lay.Line.Z, frozen: true)) continue;
            tried++;
            var held = Trim(lay, GrandLakeConfig.SampleSpacing, (line, u, width) => HoldsAcross(line, u, width, cell));
            if (held is not null && others is { Value.Count: > 0 })
                held = Trim(held, GrandLakeConfig.SampleSpacing, (line, u, width) => ClearsLakes(line, u, width, others.Value));
            if (held is not null && ClearsSpawn(held)) lays.Add((held, FlankScore(held)));
        }

        // The landmarks last, best lays first: their verdicts are the dear ones. What room they leave decides
        lays.Sort(static (a, b) => b.Score.CompareTo(a.Score));
        GrandLakeSite? best = null;
        var bestScore = float.NegativeInfinity;
        foreach (var (lay, score) in lays)
        {
            // The ones left score less even uncut
            if (score < bestScore) break;
            if (Trim(lay, 2f * GrandLakeConfig.SampleSpacing, static (line, u, width) =>
                {
                    var (x, z) = At(line, u, 0f);
                    return !MeetsLandmark(x, z, width);
                }) is not { } site) continue;
            var cut = FlankScore(site);
            if (cut <= bestScore) continue;
            best = site;
            bestScore = cut;
        }
        return best;
    }

    /// <summary>Whether cell (<paramref name="gx"/>, <paramref name="gz"/>) rolls a lake, and the cell's middle. Cells are
    /// counted in steps of half a cell: the even ones are the first grid, the odd ones the second, laid over the first's
    /// corners, and the mixed ones hold none.</summary>
    internal static bool TryRoll(int gx, int gz, out ulong hash, out float x, out float z)
    {
        (x, z) = ((gx + 1) * (float)GrandLakeConfig.CellStep, (gz + 1) * (float)GrandLakeConfig.CellStep);
        hash = 0;
        return IsSecond(gx) == IsSecond(gz)
               && TerrainSites.TryRoll(gx >> 1, gz >> 1, GrandLakeConfig.CellBlocks,
                   IsSecond(gx) ? 0x47524E32 /* "GRN2" */ : 0x47524E44 /* "GRND" */, GrandLakeConfig.Chance, 1f, out hash,
                   out _, out _, out _);
    }

    private static bool IsSecond(int g) => (g & 1) != 0;

    // The lakes of the four first-grid cells under a second-grid cell. One way only: a first-grid lake never asks
    private static List<GrandLakeSite> FirstGridLakes((int X, int Z) cell)
    {
        var lakes = new List<GrandLakeSite>();
        for (var dx = -1; dx <= 1; dx += 2)
        for (var dz = -1; dz <= 1; dz += 2)
            if (GrandLakes.SiteAt(cell.X + dx, cell.Z + dz) is { } lake) lakes.Add(lake);
        return lakes;
    }

    // Whether the water at `u` stands LakeGap clear of every one of `lakes`
    private static bool ClearsLakes(in LakeReach line, float u, float width, List<GrandLakeSite> lakes)
    {
        var (x, z) = At(line, u, 0f);
        foreach (var lake in lakes)
            if (lake.Line.Distance(x, z, out _) < lake.MaxHalfWidth + width + GrandLakeConfig.LakeGap) return false;
        return true;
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
            (0.5f * cell.X + SplitMix64.Unit(lay, 1)) * GrandLakeConfig.CellBlocks,
            (0.5f * cell.Z + SplitMix64.Unit(lay, 2)) * GrandLakeConfig.CellBlocks, cos, sin, halfLength,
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

    // In the cell and CellMargin off its far borders, so the lakes of two cells side by side keep that much apart
    private static bool InCell(float x, float z, (int X, int Z) cell)
    {
        const float room = GrandLakeConfig.CellBlocks - GrandLakeConfig.CellMargin;
        x -= cell.X * GrandLakeConfig.CellStep;
        z -= cell.Z * GrandLakeConfig.CellStep;
        return x >= 0f && x < room && z >= 0f && z < room;
    }

    // Whether water this wide round (x, z) meets a volcano's cone, a range's body or the heart of a massif or lone peak
    private static bool MeetsLandmark(float x, float z, float width) =>
        VolcanoSites.IntersectsConeDisc(x, z, width + GrandLakeConfig.FlankReach)
        || MeetsSite(x, z, width, WorldGenerationConfig.MassifCellBlocks, WorldGenerationConfig.MassifMaxRadius, true)
        || MeetsSite(x, z, width, WorldGenerationConfig.PeakCellBlocks, WorldGenerationConfig.PeakMaxRadius, false)
        || RangeSites.IsNear(x, z, width + GrandLakeConfig.GuardBlocks * 2f);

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
