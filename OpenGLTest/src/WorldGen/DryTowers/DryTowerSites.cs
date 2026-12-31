using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.WorldGen.Anomalies;
using VoxelEngine.WorldGen.Arches;
using VoxelEngine.WorldGen.Caves;
using VoxelEngine.WorldGen.Coast;
using VoxelEngine.WorldGen.Desert;
using VoxelEngine.WorldGen.DesertRocks;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Features.Underground;
using VoxelEngine.WorldGen.Funky;
using VoxelEngine.WorldGen.LeaningRocks;
using VoxelEngine.WorldGen.Monoliths;
using VoxelEngine.WorldGen.Passages;
using VoxelEngine.WorldGen.Prows;
using VoxelEngine.WorldGen.Ranges;
using VoxelEngine.WorldGen.Spires;
using VoxelEngine.WorldGen.Water;

namespace VoxelEngine.WorldGen.DryTowers;

/// <summary>
/// Where a Dynamic world's dry towers (<see cref="DryTowerGroup"/>) stand: dry, uncut, fairly level steppe, savanna and
/// desert, at most one group per <see cref="DryTowerConfig.CellBlocks"/> cell. A cell's first few spots whose land fits
/// (<see cref="CandidatesAt"/>) are cheap to find; whether the other landforms leave one room (<see cref="Settle"/>),
/// which means building all their verdicts round it, is asked only where a chunk column meets a candidate's box.
/// <para>
/// The towers keep off every other landform and their slope banks down before it. None of those asks back, so all of them
/// stay where they were; ruins, battle towers, mires, trees, boulders, logs, outcrops, ents and wheat keep off a group in
/// turn. The verdict reads only the column functions and those landforms' verdicts, none of which reads a column this feature
/// shapes, so the column pass (<see cref="DryTowerColumns"/>) can ask. A pure function of the cell and the seed, cached per cell.
/// </para>
/// </summary>
internal static class DryTowerSites
{
    private const int Salt = 0x44525954; // "DRYT"

    private static readonly GenerationalCache<(int X, int Z), DryTowerGroup[]> Candidates =
        new(DryTowerConfig.CacheCapacity, DryTowerConfig.CacheGenerations);

    private static readonly GenerationalCache<(int X, int Z), DryTowerGroup?> Verdicts =
        new(DryTowerConfig.CacheCapacity, DryTowerConfig.CacheGenerations);

    private static readonly Func<(int X, int Z), DryTowerGroup[]> BuildCandidatesFor = BuildCandidates;

    private static readonly Func<(int X, int Z), DryTowerGroup?> BuildFor =
        static cell => CandidatesAt(cell.X, cell.Z).Select(Settle).FirstOrDefault(static group => group != null);

    /// <summary>Whether dry towers generate at all: a Dynamic world with the feature on.</summary>
    internal static bool Active => DryTowerConfig.Enabled > 0f && WorldSeed.Profile == WorldGenProfile.Dynamic;

    /// <summary>Drops every cached verdict. Only for <see cref="WorldSeed.Apply(int, WorldGenProfile)"/>, while no worldgen thread runs.</summary>
    internal static void ResetCache()
    {
        Candidates.Clear();
        Verdicts.Clear();
    }

    /// <summary>The cached group of cell (<paramref name="gx"/>, <paramref name="gz"/>), or null where it has none.</summary>
    internal static DryTowerGroup? SiteAt(int gx, int gz) => Active ? Verdicts.GetOrAdd((gx, gz), BuildFor) : null;

    // The spots of a cell whose own land can hold a group, in the order they are asked
    private static DryTowerGroup[] CandidatesAt(int gx, int gz) => Candidates.GetOrAdd((gx, gz), BuildCandidatesFor);

    /// <summary>The group whose box meets the inclusive world box (of a chunk column's size or a little more), or null. Two
    /// groups stand at least a cell's margins apart, so there is never a second.</summary>
    internal static DryTowerGroup? Meeting(int minX, int minZ, int maxX, int maxZ)
    {
        if (!Active) return null;
        const int cell = DryTowerConfig.CellBlocks;
        TerrainSites.CellRange((minX + maxX) * 0.5f, cell, (maxX - minX) * 0.5f, out var minGx, out var maxGx);
        TerrainSites.CellRange((minZ + maxZ) * 0.5f, cell, (maxZ - minZ) * 0.5f, out var minGz, out var maxGz);
        for (var gx = minGx; gx <= maxGx; gx++)
        for (var gz = minGz; gz <= maxGz; gz++)
        {
            foreach (var candidate in CandidatesAt(gx, gz))
                if (candidate.Meets(minX, minZ, maxX, maxZ) && SiteAt(gx, gz) is { } group && group.Meets(minX, minZ, maxX, maxZ))
                    return group;
        }
        return null;
    }

    /// <summary>Whether a group's box meets the inclusive world box (a ruin or a battle tower keeps clear of it).</summary>
    internal static bool Meets(int minX, int minZ, int maxX, int maxZ) => Meeting(minX, minZ, maxX, maxZ) != null;

    /// <summary>Whether column (x, z) lies on a tower or its scree slope, or within <paramref name="margin"/> blocks of the
    /// slope's end.</summary>
    internal static bool IsNear(int x, int z, float margin)
    {
        var reach = (int)MathF.Ceiling(margin);
        if (Meeting(x - reach, z - reach, x + reach, z + reach) is not { } group) return false;
        var down = group.DownSlope(x + 0.5f, z + 0.5f, out var distance);
        return down <= 1f || distance * (1f - 1f / down) <= margin;
    }

    /// <summary>The tree gate's hook: no tree on a tower or its slope, and only <see cref="DryTowerConfig.TreeKeep"/> of the
    /// candidates (by their 0..1 <paramref name="relativeHash"/>) close round it.</summary>
    internal static bool ClearsTree(int x, int z, float relativeHash)
    {
        const int margin = (int)DryTowerConfig.TreeMargin;
        if (Meeting(x - margin, z - margin, x + margin, z + margin) is not { } group) return false;
        var down = group.DownSlope(x + 0.5f, z + 0.5f, out var distance);
        if (down <= DryTowerConfig.TreeFree) return true;
        return relativeHash >= DryTowerConfig.TreeKeep && (down <= 1f || distance * (1f - 1f / down) <= DryTowerConfig.TreeMargin);
    }

    private static DryTowerGroup[] BuildCandidates((int X, int Z) cell)
    {
        const int size = DryTowerConfig.CellBlocks;
        const int margin = DryTowerConfig.Reach;
        const int span = size - 2 * margin;
        var hash = SplitMix64.Hash(cell.X, cell.Z, WorldGenerationConfig.Seed ^ Salt);
        if (SplitMix64.Unit(hash, 0) >= DryTowerConfig.Chance) return [];
        var found = new List<DryTowerGroup>();
        for (var t = 0; t < DryTowerConfig.SpotTries && found.Count < DryTowerConfig.MaxCandidates; t++)
        {
            var spot = SplitMix64.Mix(hash + (ulong)t * 0x9E3779B97F4A7C15UL);
            var x = cell.X * size + margin + SplitMix64.Unit(spot, 1) * span;
            var z = cell.Z * size + margin + SplitMix64.Unit(spot, 2) * span;
            if (!MayStand(x, z, out var rock, spot) || Meets(EarlyLandforms, (int)x, (int)z)) continue;
            if (DryTowerLayout.Build(x, z, rock, SplitMix64.Mix(spot + 1)) is { } group && Fits(group)) found.Add(group);
        }
        return [.. found];
    }

    // The cheap half: past the spawn clearing, warm enough for no snow, off the Charred province, dry land all round
    private static bool MayStand(float x, float z, out DryTowerRock rock, ulong spot)
    {
        rock = DryTowerRock.Gray;
        const float clear = WorldGenerationConfig.DynamicReliefSpawnClearEnd + DryTowerConfig.Reach;
        if (x * x + z * z < clear * clear || !IsDryLand(x, z)) return false;
        // The climate of every ring point costs far less than one lake verdict, so it is asked first
        for (var k = 0; k < TerrainSites.RimPoints; k++)
        {
            TerrainSites.RimPoint(x, z, DryTowerConfig.OuterRing, k, out var rx, out var rz);
            if (!IsDryLand(rx, rz)) return false;
        }
        for (var k = 0; k < TerrainSites.RimPoints; k++)
        {
            TerrainSites.RimPoint(x, z, DryTowerConfig.InnerRing, k, out var rx, out var rz);
            // On the same grid as the ground's samples, whose lake verdicts it shares
            const int step = DryTowerConfig.SampleStep;
            if (TerrainGenerator.SurfaceWaterWeight(Snap((int)rx, step), Snap((int)rz, step)) > 0f) return false;
        }
        var biome = TerrainGenerator.BiomeWeights(x, z, out var ocean, out _);
        if (TerrainGenerator.ColdWeight(x, z) >= WorldGenerationConfig.SnowColdThreshold) return false;
        if (BiomeClassifier.VolcanicProvince(x, z, ocean) > WorldGenerationConfig.VolcanicClassifyThreshold * 0.8f) return false;
        var roll = SplitMix64.Unit(spot, 3);
        rock = biome == Biome.Desert ? roll < 0.65f ? DryTowerRock.Red : DryTowerRock.Sand
            : biome == Biome.Savanna && roll < 0.6f ? DryTowerRock.Buff : DryTowerRock.Gray;
        return true;
    }

    // Land of the drier biomes, off the coast
    private static bool IsDryLand(float x, float z) =>
        TerrainGenerator.BiomeWeights(x, z, out var ocean, out _) is Biome.Steppe or Biome.Savanna or Biome.Desert
        && ocean <= 0f;

    // The whole slope lies on dry land, its inner part and each tower's foot on ground that is level, dry and uncut
    private static bool Fits(DryTowerGroup group)
    {
        foreach (var tower in group.Towers)
        {
            TerrainSites.RimRange(tower.X, tower.Z, 20f, TerrainGenerator.LandHeightAt, out var least, out var most);
            if (most - least > DryTowerConfig.MaxTowerGroundSpread) return false;
        }
        if (CoreMeets(group, EarlyLandforms)) return false;
        var (low, high) = (float.MaxValue, float.MinValue);
        var (innerLow, innerHigh) = (float.MaxValue, float.MinValue);
        const int step = DryTowerConfig.SampleStep;
        for (var x = Snap(group.MinX, step); x <= group.MaxX; x += step)
        for (var z = Snap(group.MinZ, step); z <= group.MaxZ; z += step)
        {
            var down = group.DownSlope(x, z, out _);
            if (down > 1f) continue;
            if (!IsDryLand(x, z)) return false;
            var ground = TerrainGenerator.LandHeightAt(x, z);
            (low, high) = (MathF.Min(low, ground), MathF.Max(high, ground));
            if (high - low > DryTowerConfig.MaxGroundSpread) return false;
            if (down > DryTowerConfig.InnerSlope) continue;
            (innerLow, innerHigh) = (MathF.Min(innerLow, ground), MathF.Max(innerHigh, ground));
            if (innerHigh - innerLow > DryTowerConfig.MaxInnerSpread
                || TerrainGenerator.SurfaceWaterWeight(x, z) > 0f || TerrainGenerator.CutDepthAt(x, z) != 0) return false;
        }
        return innerLow >= WorldGenerationConfig.SeaLevel + DryTowerConfig.MinGroundAboveSea;
    }

    // The group on the ground the other landforms leave it, or null when one of them stands too near its towers
    private static DryTowerGroup? Settle(DryTowerGroup group)
    {
        if (CoreMeets(group, LateLandforms)) return null;
        const int size = DryTowerConfig.ClearTile;
        var taken = new bool[(group.MaxX - group.MinX) / size + 1, (group.MaxZ - group.MinZ) / size + 1];
        for (var i = 0; i < taken.GetLength(0); i++)
        for (var j = 0; j < taken.GetLength(1); j++)
        {
            var (x, z) = (group.MinX + i * size, group.MinZ + j * size);
            var down = group.DownSlope(x + TileHalf, z + TileHalf, out var distance);
            if (distance - TileCorner <= distance / MathF.Max(down, 0.001f) * (DryTowerConfig.BoulderEnd + 0.1f))
                taken[i, j] = Meets(EarlyLandforms, x, z) || Meets(LateLandforms, x, z);
        }
        return group.On(new DryTowerGround(group.MinX, group.MinZ, taken));
    }

    // Whether any of the landforms stands on the towers' own ground
    private static bool CoreMeets(DryTowerGroup group, Func<int, int, int, int, bool>[] landforms)
    {
        var core = new List<(int X, int Z)>();
        foreach (var tower in group.Towers)
        {
            const int reach = (int)DryTowerConfig.CoreClear;
            // On one grid for the whole world, so the candidates of a cell share the column functions' cached samples
            for (var x = Snap(tower.Box.MinX - reach, DryTowerConfig.ClearTile); x <= tower.Box.MaxX + reach; x += DryTowerConfig.ClearTile)
            for (var z = Snap(tower.Box.MinZ - reach, DryTowerConfig.ClearTile); z <= tower.Box.MaxZ + reach; z += DryTowerConfig.ClearTile)
                if (tower.Distance(x + TileHalf, z + TileHalf) - TileCorner <= DryTowerConfig.CoreClear) core.Add((x, z));
        }
        return Array.Exists(landforms, meets => core.Exists(tile => meets(tile.X, tile.Z, tile.X + TileMax, tile.Z + TileMax)));
    }

    private static int Snap(int at, int step) => (int)MathF.Floor(at / (float)step) * step;

    private static bool Meets(Func<int, int, int, int, bool>[] landforms, int x, int z) =>
        Array.Exists(landforms, meets => meets(x, z, x + TileMax, z + TileMax));

    private const float TileHalf = DryTowerConfig.ClearTile * 0.5f;
    private const float TileCorner = TileHalf * 1.415f;
    private const int TileMax = DryTowerConfig.ClearTile - 1;

    // Every landform and pool a group keeps off, asked one way only. The ones that cover whole stretches of land and the
    // ones whose verdicts cost little rule a spot out before it is a candidate
    private static readonly Func<int, int, int, int, bool>[] EarlyLandforms =
    [
        static (x0, z0, x1, z1) => RangeSites.IsNear((x0 + x1) * 0.5f, (z0 + z1) * 0.5f, (x1 - x0) * 0.5f),
        static (x0, z0, x1, z1) => RockTowers.IsNear((x0 + x1) * 0.5f, (z0 + z1) * 0.5f, (x1 - x0) * 0.5f),
        FeatureExclusion.Intersects,
        OasisGenerator.Meets,
        OilPools.Meets,
        SaltFlats.Meets,
        Apart(DesertRockSites.Meets),
        // A patch is far wider than a tile, so its corner answers for it
        static (x0, z0, _, _) => FunkyTerrain.Reshapes(x0, z0, x0, z0, 1),
    ];

    // The ones whose verdicts cost more, the cheaper first
    private static readonly Func<int, int, int, int, bool>[] LateLandforms =
    [
        static (x0, z0, x1, z1) => WaterfallSites.NearLavaRivers((x0 + x1) * 0.5f, (z0 + z1) * 0.5f),
        Apart(CliffProwSites.Meets),
        SeaCliffSites.Meets,
        static (x0, z0, x1, z1) => WorldFeatureConfig.HotSpringsEnabled && HotSpringGenerator.Meets(x0, z0, x1, z1),
        WaterfallSites.Meets,
        SpireFalls.Meets,
        Apart(SpireSites.Meets),
        Apart(MegaArchSites.Meets),
        Apart(AnomalySites.Meets),
        DesertSinkholes.Meets,
        MountainPassages.Meets,
        Apart(MonolithSites.Meets),
        Apart(LeaningRockSites.Meets),
    ];

    // A landmark is kept LandmarkGap blocks off
    private static Func<int, int, int, int, bool> Apart(Func<int, int, int, int, bool> meets)
    {
        const int gap = DryTowerConfig.LandmarkGap;
        return (x0, z0, x1, z1) => meets(x0 - gap, z0 - gap, x1 + gap, z1 + gap);
    }
}
