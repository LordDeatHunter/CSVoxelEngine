using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Ranges;
using VoxelEngine.WorldGen.Water;

namespace VoxelEngine.WorldGen.Alps;

/// <summary>
/// The verdict of one cell of the alpine regions (<see cref="AlpineRegions"/>): of a few spots whose whole ground is
/// temperate land of even height, clear of the spawn, the one with the fewest other mountains across its rim, with its ridges,
/// horns and trail laid out from the cell's hash. Reads the climate, the older land forms' verdicts and the land without
/// them (<see cref="TerrainGenerator.WildFreeLandHeight"/>), never a height it feeds.
/// </summary>
internal static class AlpineVerdict
{
    internal static AlpineSite? Build((int X, int Z) cell)
    {
        if (!AlpineRegions.Active || !TerrainSites.TryRoll(cell.X, cell.Z, AlpineConfig.CellBlocks, AlpineConfig.Salt,
                AlpineConfig.Chance, 1f, out var hash, out _, out _, out _)) return null;
        AlpineSite? best = null;
        var (fewest, compared, chosen) = (int.MaxValue, 0, 0UL);
        for (var t = 0; t < AlpineConfig.SpotTries && compared < AlpineConfig.SpotsCompared && fewest > 0; t++)
        {
            var own = SplitMix64.Mix(hash + (ulong)t * 0x9E3779B97F4A7C15UL);
            if (TrySpot(cell, own) is not { } site) continue;
            compared++;
            var crossed = MountainsAcrossRim(site);
            if (crossed >= fewest) continue;
            (best, fewest, chosen) = (site, crossed, own);
        }
        if (best is not null) best.Trails = Trails(best, chosen);
        return best;
    }

    private static AlpineSite? TrySpot((int X, int Z) cell, ulong hash)
    {
        var halfLength = MathUtils.Lerp(AlpineConfig.MinHalfLength, AlpineConfig.MaxHalfLength, SplitMix64.Unit(hash, 1));
        var halfWidth = MathUtils.Lerp(AlpineConfig.MinHalfWidth, AlpineConfig.MaxHalfWidth, SplitMix64.Unit(hash, 2));
        // Wholly inside its cell, so a column asks one cell only
        var reach = AlpineSite.ReachOf(halfLength, halfWidth) + 1f;
        var room = AlpineConfig.CellBlocks - 2f * reach;
        var x = cell.X * (float)AlpineConfig.CellBlocks + reach + room * SplitMix64.Unit(hash, 3);
        var z = cell.Z * (float)AlpineConfig.CellBlocks + reach + room * SplitMix64.Unit(hash, 4);
        var clear = reach + WorldGenerationConfig.DynamicReliefSpawnClearStart;
        if (x * x + z * z < clear * clear) return null;
        var heading = SplitMix64.Unit(hash, 5) * MathF.PI;
        var (headingX, headingZ) = (MathF.Cos(heading), MathF.Sin(heading));
        var frame = new AlpineSite(x, z, headingX, headingZ, halfLength, halfWidth);
        if (!HoldsClimate(frame) || !TryLand(frame, out var ground)) return null;

        var headroom = TrailRangeConfig.CeilingHeight - AlpineConfig.CeilingMargin - AlpineSite.FloorOver(ground);
        var highest = MathF.Min(headroom, MathUtils.Lerp(AlpineConfig.MinHornRise, AlpineConfig.MaxHornRise, SplitMix64.Unit(hash, 41)));
        if (highest < AlpineConfig.LeastHornRise) return null;
        var ridges = Ridges(hash, halfWidth, highest);
        var horns = Horns(frame, hash, ridges, highest);
        if (horns.Length == 0) return null;
        return new AlpineSite(x, z, headingX, headingZ, halfLength, halfWidth)
        {
            WallSide = SplitMix64.Unit(hash, 6) < 0.5f ? -1 : 1,
            Base = ground,
            Ridges = ridges,
            Horns = horns,
        };
    }

    // Whether the climate carries the middle of the region whole and most of the rest, and no winding lake may lie in it
    private static bool HoldsClimate(AlpineSite site)
    {
        if (Held(site, 0f, 0f) < 1f) return false;
        var (points, held) = (0, 0);
        var spare = 0;
        for (var pass = 0; pass < 2; pass++)
        for (var a = -site.HalfLength; a <= site.HalfLength; a += AlpineConfig.ProbeStep)
        for (var c = -site.HalfWidth; c <= site.HalfWidth; c += AlpineConfig.ProbeStep)
        {
            if (site.EdgeAt(a, c) < 0f) continue;
            if (pass == 0) points++;
            else if (Held(site, a, c) >= 1f) held++;
            else if (++spare > (1f - AlpineConfig.MinHeldShare) * points) return false;
        }
        return held > 0;
    }

    private static float Held(AlpineSite site, float along, float across)
    {
        var (x, z) = site.PointAt(along, across);
        return WindingLakes.MayLieNear(x, z, 0.75f * AlpineConfig.ProbeStep) ? 0f
            : AlpineRegions.HeldAt(x, z, CraggyClimate.At(x, z));
    }

    // The mean height of the land under the region, where it lies even enough
    private static bool TryLand(AlpineSite site, out float ground)
    {
        var (points, sum, lowest, highest) = (0, 0f, float.MaxValue, float.MinValue);
        const float step = 2f * AlpineConfig.ProbeStep;
        for (var a = -site.HalfLength; a <= site.HalfLength; a += step)
        for (var c = -site.HalfWidth; c <= site.HalfWidth; c += step)
        {
            if (site.EdgeAt(a, c) < 0f || Held(site, a, c) < 0.5f) continue;
            var (x, z) = site.PointAt(a, c);
            var height = TerrainGenerator.WildFreeLandHeight(x, z);
            points++;
            sum += height;
            lowest = MathF.Min(lowest, height);
            highest = MathF.Max(highest, height);
        }
        ground = sum / Math.Max(points, 1);
        return highest - lowest <= AlpineConfig.MaxLandSpread;
    }

    // How many points of the rim lie on another mountain, which the region would cut in two
    private static int MountainsAcrossRim(AlpineSite site)
    {
        const int points = 40;
        var crossed = 0;
        for (var k = 0; k < points; k++)
        {
            var angle = MathF.Tau * k / points;
            var (x, z) = site.PointAt(0.93f * site.HalfLength * MathF.Cos(angle), 0.93f * site.HalfWidth * MathF.Sin(angle));
            if (WildMassifs.IsNear(x, z, 0f) || RockTowers.IsNear(x, z, 0f) || CraggyRanges.IsSpotNear(x, z, 0f)
                || TrailRanges.IsNear(x, z, 0f)) crossed++;
        }
        return crossed;
    }

    // Crest lines a spacing apart across the region, the middle ones the highest
    private static AlpineRidge[] Ridges(ulong hash, float halfWidth, float highest)
    {
        var count = Math.Max(3, (int)(2f * (halfWidth - 30f) / AlpineConfig.RidgeSpacing));
        var ridges = new AlpineRidge[count];
        for (var k = 0; k < count; k++)
        {
            var place = k - 0.5f * (count - 1);
            var middle = 1f - 0.14f * MathF.Abs(place) / MathF.Max(1f, 0.5f * (count - 1));
            ridges[k] = new AlpineRidge(
                AlpineConfig.RidgeSpacing * place + AlpineConfig.RidgeJitter * (2f * SplitMix64.Unit(hash, 20 + k) - 1f),
                middle * highest * MathUtils.Lerp(AlpineConfig.MinRidgeShare, AlpineConfig.MaxRidgeShare, SplitMix64.Unit(hash, 30 + k)),
                (int)(hash & 1023) + k);
        }
        return ridges;
    }

    // The main horn on a middle ridge, the others on ridges of their own farther along; none without the main one, and only
    // where the climate carries a horn whole
    private static AlpineHorn[] Horns(AlpineSite frame, ulong hash, AlpineRidge[] ridges, float main)
    {
        var count = Math.Min(1 + (int)(SplitMix64.Unit(hash, 40) * AlpineConfig.MaxHorns), ridges.Length);
        var middle = (ridges.Length - 1) / 2 + (ridges.Length % 2 == 0 && SplitMix64.Unit(hash, 42) < 0.5f ? 1 : 0);
        var horns = new List<AlpineHorn>(count);
        var side = SplitMix64.Unit(hash, 43) < 0.5f ? -1f : 1f;
        for (var h = 0; h < count; h++)
        {
            var ridge = (middle + (h & 1) * 2 * (h > 0 ? 1 : 0) - (h == 2 ? 1 : 0) + ridges.Length) % ridges.Length;
            var along = frame.HalfLength * (h == 0 ? 0.3f * (2f * SplitMix64.Unit(hash, 44) - 1f)
                : (h == 1 ? side : -side) * MathUtils.Lerp(0.3f, 0.5f, SplitMix64.Unit(hash, 44 + h)));
            var rise = h == 0 ? main : main * MathUtils.Lerp(AlpineConfig.LesserHornShare - 0.06f, AlpineConfig.LesserHornShare + 0.06f,
                SplitMix64.Unit(hash, 50 + h));
            var (across, foot) = (ridges[ridge].Across, 0.7f * AlpineConfig.HornRadiusShare * rise);
            if (Held(frame, along, across) < 1f || Held(frame, along - foot, across) < 1f || Held(frame, along + foot, across) < 1f)
            {
                if (h == 0) return [];
                continue;
            }
            var (x, z) = AlpineShape.WorldPoint(frame, along, across);
            horns.Add(new AlpineHorn(ridge, along, across, rise, rise * AlpineConfig.HornRadiusShare,
                40f + 60f * SplitMix64.Unit(hash, 54 + h), x, z));
        }
        return horns.ToArray();
    }

    // One way up the main horn's ridge, from the valley over the ramp to the saddle beside the horn
    private static RangeTrail[] Trails(AlpineSite site, ulong hash)
    {
        var ridge = site.Horns[0].Ridge;
        var face = new AlpineTrailFace(site, ridge);
        for (var t = 0; t < TrailRangeConfig.TrailTries; t++)
            if (TrailTracer.Trace(face, SplitMix64.Mix(hash + 1000 + (ulong)t), face.Goal, open: true) is { } trail
                && trail.Nodes[^1].Y - trail.Nodes[0].Y > 0.6f * (face.Goal - site.Floor)) return [trail];
        return [];
    }
}
