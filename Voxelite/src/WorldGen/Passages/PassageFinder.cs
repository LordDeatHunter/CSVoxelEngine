using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Anomalies;
using VoxelEngine.WorldGen.Arches;
using VoxelEngine.WorldGen.Features.Underground;
using VoxelEngine.WorldGen.Funky;
using VoxelEngine.WorldGen.Monoliths;
using VoxelEngine.WorldGen.Ranges;
using VoxelEngine.WorldGen.Spires;
using VoxelEngine.WorldGen.Water;

namespace VoxelEngine.WorldGen.Passages;

/// <summary>
/// The verdict of one cell of the mountain passages (<see cref="MountainPassages"/>): the best of the crossings
/// <see cref="PassageScan"/> finds that holds up on the exact land. Its floor runs between the levels of its two feet; a
/// mouth opens where the land first carries a roof from wall to wall; between the mouths the roof never thins, and in front
/// of each lies open, dry land at the floor's level. Nothing else may cut or stand on it: no ravine, canyon, water, trail,
/// hollow or sculpted form. Reads the land height and those features' verdicts, none of which reads a passage.
/// </summary>
internal static class PassageFinder
{
    // Blocks between two samples along the way, and across it
    private const float Along = 3f;
    private const float Across = 4f;

    internal static MountainPassage? Build((int X, int Z) cell)
    {
        if (!TerrainSites.TryRoll(cell.X, cell.Z, PassageConfig.CellBlocks, PassageConfig.Salt, PassageConfig.Chance, 1f,
                out var hash, out _, out _, out _))
            return null;
        var failed = new List<(float X, float Z)>();
        var scan = PassageScan.Of(cell.X, cell.Z);
        if (scan is null) return null;
        var lone = SplitMix64.Unit(hash, 3) < PassageConfig.LoneShare;
        foreach (var line in scan.Lines(hash, lone))
        {
            if (IsBeside(failed, line)) continue;
            if (Judge(scan, line, lone, SplitMix64.Mix(hash + (ulong)failed.Count * 0x9E3779B97F4A7C15UL)) is { } site) return site;
            failed.Add((line.X, line.Z));
            if (failed.Count >= PassageConfig.Tries) return null;
        }
        return null;
    }

    // Whether a line runs where another has just failed: its neighbor would for the same reason
    private static bool IsBeside(List<(float X, float Z)> failed, in PassageLine line)
    {
        foreach (var (x, z) in failed)
        {
            var dx = line.X - x;
            var dz = line.Z - z;
            if (dx * dx + dz * dz < PassageConfig.TrySpacing * PassageConfig.TrySpacing) return true;
        }
        return false;
    }

    private static float LandAt(float x, float z) => TerrainGenerator.LandHeightAt(x, z);

    private static MountainPassage? Judge(PassageScan scan, in PassageLine line, bool lone, ulong hash)
    {
        // An alpine region keeps its ridges whole
        if (Alps.AlpineRegions.IsNear(line.X, line.Z, line.ToA + line.ToB)) return null;
        // The feet on the exact land, a block of grid closer or farther than the scan saw them
        if (!TryFoot(line, -1f, line.ToA, out var footA, out var floorA)
            || !TryFoot(line, 1f, line.ToB, out var footB, out var floorB)) return null;
        if (MathF.Abs(floorA - floorB) > MathF.Min(PassageConfig.MaxLevelGap, PassageConfig.MaxFloorGrade * (footA + footB)))
            return null;

        var peak = LandAt(line.X, line.Z) - 0.5f * (floorA + floorB);
        var height = MathF.Min(MathUtils.Lerp(PassageConfig.MinHeight, PassageConfig.MaxHeight, SplitMix64.Unit(hash, 1)),
            PassageConfig.MaxPeakShare * peak - 2f);
        if (height < PassageConfig.MinHeight) return null;
        var widthShare = MathUtils.Lerp(PassageConfig.MinWidthShare, PassageConfig.MaxWidthShare, SplitMix64.Unit(hash, 2));
        var bend = MathF.Min(PassageConfig.MaxBend, 0.12f * (footA + footB)) * (2f * SplitMix64.Unit(hash, 3) - 1f);
        // The rolled size if the mountain carries it, a smaller one otherwise
        MountainPassage? site = null;
        for (; site is null && height >= PassageConfig.MinHeight; height *= 0.8f)
        {
            site = WithMouths(scan, new MountainPassage(line.X, line.Z, line.DirX, line.DirZ, -footA, 0f, 0f, footB, floorA, floorB,
                Math.Clamp(height * widthShare, PassageConfig.MinHalfWidth, PassageConfig.MaxHalfWidth), height, bend, hash));
            // Under a mountain's crest, not through a block that ends beside the opening
            if (!lone && site is not null && !PassageHost.Of(site, LandAt).IsMountain) site = null;
        }
        if (site is null || !OffTheSpawn(site)) return null;
        return HasForecourt(site, -footA, -1f) && HasForecourt(site, footB, 1f) && IsWalkable(site)
               && IsUndisturbed(site) && IsClear(site)
            ? site : null;
    }

    // Where the land levels out on one side of the line, and the floor's level there
    private static bool TryFoot(in PassageLine line, float side, float near, out float distance, out float level)
    {
        level = 0f;
        for (distance = MathF.Max(8f, near - PassageConfig.ScanStep); distance <= near + PassageConfig.ScanStep; distance += 2f)
        {
            level = LandAt(line.X + side * line.DirX * distance, line.Z + side * line.DirZ * distance);
            var next = LandAt(line.X + side * line.DirX * (distance + 10f), line.Z + side * line.DirZ * (distance + 10f));
            if (level - next < 3f) return level > WorldGenerationConfig.SeaLevel + 1f;
        }
        return false;
    }

    // The passage with its mouths where the land first carries its roof, or null where it does not all the way between them
    private static MountainPassage? WithMouths(PassageScan scan, MountainPassage site)
    {
        // The scan's grid first: where even that has no room for the roof, the exact land is not worth reading
        if (!TryMouth(scan, site, site.FootA, 1f, out _) || !TryMouth(scan, site, site.FootB, -1f, out _)) return null;
        if (!TryMouth(null, site, site.FootA, 1f, out var mouthA) || !TryMouth(null, site, site.FootB, -1f, out var mouthB)) return null;
        if (mouthB - mouthA < PassageConfig.MinRoofed
            || mouthB - mouthA > MathF.Min(PassageConfig.MaxRoofed, PassageConfig.MaxLengthShare * site.Height)) return null;
        for (var along = mouthA; along <= mouthB; along += Along)
            if (!CarriesRoof(null, site, along)) return null;
        return site with { MouthA = mouthA, MouthB = mouthB };
    }

    // The first place on the way in from a foot whose land carries a roof from wall to wall
    private static bool TryMouth(PassageScan? scan, MountainPassage site, float foot, float inward, out float mouth)
    {
        for (var run = 0f; run <= PassageConfig.MaxApproach; run += 2f)
        {
            mouth = foot + inward * run;
            if (CarriesRoof(scan, site, mouth)) return true;
        }
        mouth = 0f;
        return false;
    }

    // Whether the land right across the way at one place stands over the opening with the least roof to spare; toward the
    // walls, where the arch comes down, less of it will do. By the scan's grid, with some slack, where one is given
    private static bool CarriesRoof(PassageScan? scan, MountainPassage site, float along)
    {
        var floor = site.FloorAt(along);
        var reach = site.HalfWidth * (1f + PassageConfig.WidthWander) + 0.5f * PassageConfig.SealBlocks;
        for (var aside = -reach; aside <= reach; aside += Across)
        {
            var share = 1f - 0.7f * aside * aside / (reach * reach);
            var (x, z) = site.PointAt(along, aside);
            var land = scan is null ? LandAt(x, z) : scan.LandAt(x, z) + PassageConfig.ScanSlack;
            if (land < floor + share * site.Height + PassageConfig.MinRoof) return false;
        }
        return true;
    }

    private static bool IsWet(float x, float z) => WaterBodies.WaterLevelAt(x, z) != WaterBodies.NoWater;

    // Open, dry land in front of a mouth at about the floor's level, so the daylight comes in and one walks straight out
    private static bool HasForecourt(MountainPassage site, float foot, float outward)
    {
        var level = site.FloorAt(foot);
        for (var run = 2f; run <= PassageConfig.ForecourtBlocks; run += 6f)
        for (var side = -1; side <= 1; side++)
        {
            var (x, z) = site.PointAt(foot + outward * run, side * 0.8f * site.HalfWidth);
            if (IsWet(x, z)) return false;
            var over = LandAt(x, z) - level;
            if (over > PassageConfig.ForecourtRise + (side == 0 ? 0f : 3f) || over < -PassageConfig.ForecourtDrop) return false;
        }
        return true;
    }

    // Whether the whole way is walked by single steps: outside the mouths the land may lie under the floor, and is not filled
    private static bool IsWalkable(MountainPassage site)
    {
        var last = int.MinValue;
        for (var along = site.FootA; along <= site.FootB; along += 0.5f)
        {
            var (fx, fz) = site.PointAt(along);
            var x = (int)MathF.Floor(fx);
            var z = (int)MathF.Floor(fz);
            var ground = (int)LandAt(x, z);
            var cell = site.At(x, z, ground);
            if (cell.Part == PassagePart.Wall || TerrainGenerator.CutDepthAt(x, z) > 0 || IsWet(x, z)) return false;
            if (cell.Part != PassagePart.None) ground = cell.Floor;
            if (site.FloorAt(along) - ground > PassageConfig.MaxDip || last != int.MinValue && Math.Abs(ground - last) > 1)
                return false;
            last = ground;
        }
        return true;
    }

    // Ordinary dry ground all over the footprint: no water over the floor, no cut, no trail's ledge or hollow, a biome with
    // turf or frost on it, and rock that fits the bands
    private static bool IsUndisturbed(MountainPassage site)
    {
        var reach = site.HalfWidth + PassageConfig.WaterGap;
        for (var along = site.FootA - PassageConfig.EndRun; along <= site.FootB + PassageConfig.EndRun; along += 2f * Along)
        for (var aside = -reach; aside <= reach; aside += 2f * Across)
        {
            var (x, z) = site.PointAt(along, aside);
            var biome = TerrainGenerator.BiomeWeights(x, z, out var ocean, out var desert);
            if (ocean > 0f || desert > 0f || biome is Biome.Desert or Biome.Charred or Biome.Ocean or Biome.Beach
                || BiomeClassifier.WetlandWeight(x, z, ocean) > 0f) return false;
            var land = LandAt(x, z);
            var level = WaterBodies.WaterLevelAt(x, z);
            if (level != WaterBodies.NoWater && (land < level || level > site.LowestFloor)) return false;
            if (land - site.LowestFloor + PassageConfig.SealDepth > 125f) return false;
            if (TerrainGenerator.CutDepthAt(x, z) > 0) return false;
            if (!RangeSites.IsRangeNear(x, z, 0f) && FunkyTerrain.Weight(x, z, (int)land, biome, ocean, desert,
                    TerrainGenerator.SurfaceWaterWeight(x, z), TerrainGenerator.NoWater) > 0f) return false;
        }
        return true;
    }

    private static bool OffTheSpawn(MountainPassage site)
    {
        var (minX, minZ, maxX, maxZ) = site.Box;
        long nearX = Math.Clamp(0, minX, maxX);
        long nearZ = Math.Clamp(0, minZ, maxZ);
        const long clear = PassageConfig.SpawnClearRadius;
        return nearX * nearX + nearZ * nearZ >= clear * clear;
    }

    // Clear of every form that folds rock into the columns or stands on them, and of the trails
    private static bool IsClear(MountainPassage site)
    {
        var (minX, minZ, maxX, maxZ) = site.Box;
        if (FeatureExclusion.Intersects(minX, minZ, maxX, maxZ) || WaterfallSites.Meets(minX, minZ, maxX, maxZ)
            || HotSpringGenerator.Meets(minX, minZ, maxX, maxZ)) return false;
        const int gap = PassageConfig.FormGap;
        (minX, minZ, maxX, maxZ) = (minX - gap, minZ - gap, maxX + gap, maxZ + gap);
        return !SpireSites.Meets(minX, minZ, maxX, maxZ) && !MegaArchSites.Meets(minX, minZ, maxX, maxZ)
               && !MonolithSites.Meets(minX, minZ, maxX, maxZ) && !AnomalySites.Meets(minX, minZ, maxX, maxZ);
    }
}
