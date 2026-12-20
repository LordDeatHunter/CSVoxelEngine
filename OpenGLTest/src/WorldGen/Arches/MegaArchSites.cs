using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Coast;
using VoxelEngine.WorldGen.Funky;
using VoxelEngine.WorldGen.Ranges;
using VoxelEngine.WorldGen.Spires;
using VoxelEngine.WorldGen.Volcanoes;
using VoxelEngine.WorldGen.Water;

namespace VoxelEngine.WorldGen.Arches;

/// <summary>
/// Where a Dynamic world's mega arches (<see cref="MegaArch"/>) stand. One candidate per
/// <see cref="MegaArchConfig.CellBlocks"/> cell, rolled with <see cref="MegaArchConfig.Chance"/>, rolls its size
/// (<c>u^SizeSkew</c>, so small arches are common and huge ones rare), its axis and its pillar row, and is kept:
/// <list type="bullet">
/// <item>on water, when its center lies in the sea or a lake and every pillar and every arch's middle holds water of
/// one level, each pillar's floor <see cref="MegaArchConfig.MinDepth"/>..<see cref="MegaArchConfig.MaxDepth"/> under
/// it: the arches open at the waterline;</item>
/// <item>on land, when its center is forest, steppe, savanna or taiga below the snow line and off an extreme range's
/// bare body, and the whole footprint is dry ground spreading at most <see cref="MegaArchConfig.LandMinSpread"/>..
/// <see cref="MegaArchConfig.LandMaxSpread"/> (by size) over the sea: open ground under the arches, the crown measured
/// from the highest of it.</item>
/// </list>
/// Both keep out of the spawn clearing, the Charred line, every excluded footprint, the volcano cones, the spire
/// clusters and the sea cliffs' sites, and under the terrain ceiling. The verdict reads the column functions and the
/// real columns (<see cref="WaterfallProbe"/>, computed without spires, arches or falls), never
/// <see cref="ColumnCache"/>, so the column pass that folds the arch in (<see cref="MegaArchColumns"/>) can ask for
/// it. A pure function of the cell and the seed, cached per cell.
/// </summary>
internal static class MegaArchSites
{
    private const int Salt = 0x4D415243; // "MARC"

    /// <summary>The farthest any cell of an arch lies from its center: half the longest row, its end overhang and the
    /// widest skirted, stretched, bulged pillar.</summary>
    internal static readonly int Reach = (int)MathF.Ceiling(
        1.5f * (2f * MegaArchConfig.MaxPillarRadius + MegaArchConfig.MaxSpan) * (1f + MegaArchConfig.SpacingJitter)
        + MegaArchConfig.MaxPillarRadius * (1f + MegaArchConfig.PillarSkirt) * MegaArchConfig.PillarStretch
        * (1f + SpireConfig.LobeAmplitude + SpireConfig.LedgeJitter) + MegaArchConfig.PillarMaxLean) + 4;

    private static readonly GenerationalCache<(int X, int Z), MegaArch?> Cache =
        new(MegaArchConfig.CacheCapacity, MegaArchConfig.CacheGenerations);

    private static readonly Func<(int X, int Z), MegaArch?> BuildFor = Build;

    /// <summary>Whether mega arches generate at all: a Dynamic world with the feature (and water) on.</summary>
    internal static bool Active => MegaArchConfig.Enabled > 0f && WorldSeed.Profile == WorldGenProfile.Dynamic
                                                               && WorldGenerationConfig.WaterEnabled;

    /// <summary>Drops every cached verdict. Only for <see cref="WorldSeed.Apply"/>, while no worldgen thread runs.</summary>
    internal static void ResetCache() => Cache.Clear();

    /// <summary>The cached arch of cell (<paramref name="gx"/>, <paramref name="gz"/>), or null where it has none.</summary>
    internal static MegaArch? ArchAt(int gx, int gz) => Active ? Cache.GetOrAdd((gx, gz), BuildFor) : null;

    /// <summary>Adds to <paramref name="into"/> every arch whose box meets the inclusive world box; false when none does.</summary>
    internal static bool ArchesMeeting(int minX, int minZ, int maxX, int maxZ, List<MegaArch> into)
    {
        if (!Active) return false;
        var found = false;
        const int cell = MegaArchConfig.CellBlocks;
        for (var gx = FloorDiv(minX - Reach, cell); gx <= FloorDiv(maxX + Reach, cell); gx++)
        for (var gz = FloorDiv(minZ - Reach, cell); gz <= FloorDiv(maxZ + Reach, cell); gz++)
        {
            if (ArchAt(gx, gz) is not { } arch || !arch.Meets(minX, minZ, maxX, maxZ)) continue;
            into.Add(arch);
            found = true;
        }
        return found;
    }

    /// <summary>Whether any arch's box meets the inclusive world box (a structure or a waterfall keeps clear of them).</summary>
    internal static bool Meets(int minX, int minZ, int maxX, int maxZ)
    {
        if (!Active) return false;
        const int cell = MegaArchConfig.CellBlocks;
        for (var gx = FloorDiv(minX - Reach, cell); gx <= FloorDiv(maxX + Reach, cell); gx++)
        for (var gz = FloorDiv(minZ - Reach, cell); gz <= FloorDiv(maxZ + Reach, cell); gz++)
            if (ArchAt(gx, gz)?.Meets(minX, minZ, maxX, maxZ) == true) return true;
        return false;
    }

    /// <summary>The uncached verdict of a cell (see the class summary).</summary>
    internal static MegaArch? Build((int X, int Z) cell)
    {
        const int size = MegaArchConfig.CellBlocks;
        const int margin = MegaArchConfig.CellMargin;
        var hash = SplitMix64.Hash(cell.X, cell.Z, WorldGenerationConfig.Seed ^ Salt);
        if (SplitMix64.Unit(hash, 0) >= MegaArchConfig.Chance) return null;

        const int span = size - 2 * margin;
        var cx = cell.X * size + margin + SplitMix64.Unit(hash, 1) * span;
        var cz = cell.Z * size + margin + SplitMix64.Unit(hash, 2) * span;
        const float clear = MegaArchConfig.SpawnClearRadius;
        if (cx * cx + cz * cz < clear * clear) return null;
        if (WaterfallSites.NearLavaRivers(cx, cz)) return null;

        var biome = TerrainGenerator.BiomeAt(cx, cz);
        if (biome is Biome.Charred or Biome.Desert) return null;
        var wet = biome == Biome.Ocean
                  || TerrainGenerator.SurfaceWaterWeight(cx, cz) >= WorldGenerationConfig.WaterBodyThreshold;
        if (!wet && !HoldsLandArch(cx, cz, biome)) return null;

        var layout = Layout.Roll(cx, cz, hash);
        var (minX, minZ, maxX, maxZ) = layout.Box();
        if (FeatureExclusion.Intersects(minX, minZ, maxX, maxZ)) return null;
        if (VolcanoSites.IntersectsConeDisc(cx, cz, Reach)) return null;
        if (WildMassifs.IsNear(cx, cz, Reach)) return null;
        if (SeaCliffSites.Meets(minX, minZ, maxX, maxZ)) return null;
        const int gap = MegaArchConfig.SpireGap;
        if (SpireSites.Meets(minX - gap, minZ - gap, maxX + gap, maxZ + gap)) return null;
        if (FunkyTerrain.Reshapes(minX, minZ, maxX, maxZ, MegaArchConfig.FunkySampleBlocks)) return null;

        var probe = new WaterfallProbe();
        return wet ? OnWater(layout, probe) : OnLand(layout, probe);
    }

    // The center's gates for a land arch: grassland or hill country below the snow line, off a range's bare body
    private static bool HoldsLandArch(float cx, float cz, Biome biome)
    {
        if (biome is not (Biome.Forest or Biome.Steppe or Biome.Savanna or Biome.Taiga)) return false;
        if (TerrainGenerator.ColdWeight(cx, cz) >= WorldGenerationConfig.SnowColdThreshold) return false;
        return ExtremeRanges.FunkShare(cx, cz) >= 0.5f;
    }

    // Every pillar and arch middle holds water of the center's level, each pillar's floor at an admitted depth
    private static MegaArch? OnWater(in Layout layout, WaterfallProbe probe)
    {
        var level = probe.LevelAt((int)MathF.Floor(layout.CenterX), (int)MathF.Floor(layout.CenterZ));
        if (level == WaterBodies.NoWater) return null;
        var floors = new int[layout.Count];
        for (var i = 0; i < layout.Count; i++)
        {
            var (px, pz) = layout.PillarAt(i);
            if (probe.LevelAt(px, pz) != level) return null;
            var floor = probe.Height(px, pz);
            var depth = level - floor;
            if (depth < MegaArchConfig.MinDepth || depth > MegaArchConfig.MaxDepth) return null;
            floors[i] = floor;
        }
        for (var i = 0; i + 1 < layout.Count; i++)
        {
            var (mx, mz) = layout.ArchMidAt(i);
            if (probe.LevelAt(mx, mz) != level) return null;
        }
        return layout.Build(wet: true, level, floors);
    }

    // The whole footprint is dry ground of a bounded spread over the sea; the crown stands over its highest point
    private static MegaArch? OnLand(in Layout layout, WaterfallProbe probe)
    {
        var low = int.MaxValue;
        var high = int.MinValue;
        var halfLength = layout.HalfLength;
        var halfWidth = layout.HalfWidth;
        for (var u = -halfLength; u <= halfLength; u += MegaArchConfig.SampleStep)
        for (var v = -halfWidth; v <= halfWidth; v += MegaArchConfig.SampleStep)
        {
            var (x, z) = layout.At(u, v);
            if (!probe.IsDry(x, z)) return null;
            var ground = probe.Height(x, z);
            low = Math.Min(low, ground);
            high = Math.Max(high, ground);
        }
        var spread = MathUtils.Lerp(MegaArchConfig.LandMinSpread, MegaArchConfig.LandMaxSpread, layout.Size);
        if (high - low > spread) return null;
        if (low < WorldGenerationConfig.SeaLevel + MegaArchConfig.LandMinAboveSea) return null;

        var floors = new int[layout.Count];
        for (var i = 0; i < layout.Count; i++)
        {
            var (px, pz) = layout.PillarAt(i);
            if (!probe.IsDry(px, pz)) return null;
            floors[i] = probe.Height(px, pz);
        }
        return layout.Build(wet: false, high, floors);
    }

    /// <summary>
    /// A candidate's rolled layout before its ground is known: its size, axis, pillar row and roof proportions, all
    /// from the cell's hash.
    /// </summary>
    private readonly struct Layout
    {
        internal readonly float CenterX, CenterZ, AxisX, AxisZ, Size;
        internal readonly int Count;
        private readonly float[] _u, _v, _radius;
        internal readonly float HalfWidth, RoofMinU, RoofMaxU, Thickness, Dome, Crown;
        private readonly bool _spike;
        private readonly float _spikeRise;
        private readonly ulong _hash;

        private Layout(float cx, float cz, ulong hash)
        {
            (CenterX, CenterZ, _hash) = (cx, cz, hash);
            Size = MathF.Pow(SplitMix64.Unit(hash, 3), MegaArchConfig.SizeSkew);
            var heading = SplitMix64.Unit(hash, 4) * MathF.PI;
            (AxisX, AxisZ) = (MathF.Cos(heading), MathF.Sin(heading));
            // Two pillars for the small arches, up to four for the largest
            Count = Math.Min(4, 2 + (int)(Size * 2.4f + SplitMix64.Unit(hash, 5) * 0.6f));

            var radius = MathUtils.Lerp(MegaArchConfig.MinPillarRadius, MegaArchConfig.MaxPillarRadius, Size);
            var spanBlocks = MathUtils.Lerp(MegaArchConfig.MinSpan, MegaArchConfig.MaxSpan, Size);
            HalfWidth = MathF.Min(MegaArchConfig.MaxHalfWidth, MathF.Max(radius * MegaArchConfig.WidthOverRadius,
                MathUtils.Lerp(MegaArchConfig.MinHalfWidth, MegaArchConfig.MaxHalfWidth, Size)));
            Thickness = MathUtils.Lerp(MegaArchConfig.MinThickness, MegaArchConfig.MaxThickness, Size);
            Dome = MathUtils.Lerp(MegaArchConfig.MinDome, MegaArchConfig.MaxDome, Size);
            Crown = MathUtils.Lerp(MegaArchConfig.MinCrown, MegaArchConfig.MaxCrown, Size);

            _u = new float[Count];
            _v = new float[Count];
            _radius = new float[Count];
            var at = 0f;
            for (var i = 0; i < Count; i++)
            {
                _radius[i] = radius * (0.85f + 0.3f * SplitMix64.Unit(hash, 10 + i));
                if (i > 0)
                {
                    var jitter = 1f + MegaArchConfig.SpacingJitter * (2f * SplitMix64.Unit(hash, 20 + i) - 1f);
                    at += (_radius[i - 1] + _radius[i] + spanBlocks) * jitter;
                }
                _u[i] = at;
                _v[i] = HalfWidth * MegaArchConfig.CrossJitter * (2f * SplitMix64.Unit(hash, 30 + i) - 1f);
            }
            // Center the row on the site
            var shift = at * 0.5f;
            for (var i = 0; i < Count; i++) _u[i] -= shift;

            _spike = Size >= MegaArchConfig.SpikeMinSize && SplitMix64.Unit(hash, 6) < MegaArchConfig.SpikeChance;
            _spikeRise = MathUtils.Lerp(MegaArchConfig.SpikeMinRise, MegaArchConfig.SpikeMaxRise, SplitMix64.Unit(hash, 7));
            RoofMinU = _u[0] - _radius[0] * MegaArchConfig.EndOverhang;
            // A spire leg stands at the roof's end: the roof stops at its center so its point rises clear
            RoofMaxU = _spike ? _u[Count - 1] : _u[Count - 1] + _radius[Count - 1] * MegaArchConfig.EndOverhang;
        }

        internal static Layout Roll(float cx, float cz, ulong hash) => new(cx, cz, hash);

        internal float HalfLength => MathF.Max(-RoofMinU, RoofMaxU) + 2f;

        internal (int X, int Z) At(float u, float v) =>
            ((int)MathF.Floor(CenterX + AxisX * u - AxisZ * v), (int)MathF.Floor(CenterZ + AxisZ * u + AxisX * v));

        internal (int X, int Z) PillarAt(int i) => At(_u[i], _v[i]);

        internal (int X, int Z) ArchMidAt(int i) => At((_u[i] + _u[i + 1]) * 0.5f, 0f);

        /// <summary>A generous world box of the candidate (the exclusion gates' footprint).</summary>
        internal (int MinX, int MinZ, int MaxX, int MaxZ) Box()
        {
            var r = MathF.Max(HalfLength, HalfWidth) + MegaArchConfig.MaxPillarRadius * 2f;
            return ((int)(CenterX - r), (int)(CenterZ - r), (int)(CenterX + r), (int)(CenterZ + r));
        }

        // How far along the axis the roof stays down over each pillar: a little inside its face, so the leg always
        // reaches into the roof
        private float[] PillarHalves()
        {
            var halves = new float[Count];
            for (var i = 0; i < Count; i++) halves[i] = _radius[i] * MegaArchConfig.PillarSeatShare;
            return halves;
        }

        /// <summary>The arch on its measured floors, or null when it would rise past the terrain ceiling.</summary>
        internal MegaArch? Build(bool wet, int floorY, int[] floors)
        {
            var crownY = floorY + (int)MathF.Round(Crown);
            var baseUnder = crownY - (crownY - floorY) * MegaArchConfig.CrownRiseShare;
            var roofTop = crownY + Thickness;
            var ceiling = (int)WorldGenerationConfig.DynamicReliefCeilingHeight - MegaArchConfig.CeilingClearance;
            var spikeTop = _spike ? roofTop + Dome + _spikeRise : 0f;
            if (MathF.Max(roofTop + Dome + MegaArchConfig.TopBump + MegaArchConfig.TopDetail, spikeTop) + 2f > ceiling)
                return null;

            var pillars = new SweptForm[Count];
            for (var i = 0; i < Count; i++)
            {
                var (px, pz) = (CenterX + AxisX * _u[i] - AxisZ * _v[i], CenterZ + AxisZ * _u[i] + AxisX * _v[i]);
                var pillarHash = SplitMix64.Hash(i, (int)_hash, (int)(_hash >> 32));
                // Each leg leans a little toward the roof's middle, so the row reads as legs rather than posts
                var lean = MegaArchConfig.PillarMaxLean * SplitMix64.Unit(pillarHash, 0) * -MathF.Sign(_u[i]);
                var spike = _spike && i == Count - 1;
                var top = spike ? spikeTop : baseUnder + MegaArchConfig.PillarOverlap;
                var height = Math.Max(4, (int)MathF.Ceiling(top - floors[i]));
                var r = _radius[i];
                pillars[i] = new SweptForm(px, pz, floors[i], height, AxisX * lean, AxisZ * lean, 1f, r,
                    spike ? MegaArchConfig.SpikeTip : r * MegaArchConfig.PillarTopShare,
                    spike ? MegaArchConfig.SpikeTaper : 1f, MegaArchConfig.PillarSkirt,
                    // Stretched across the axis, so a leg fills the wall's thickness
                    -AxisZ, AxisX, MegaArchConfig.PillarStretch, MegaArchConfig.PillarStretch, pillarHash);
            }
            return new MegaArch(CenterX, CenterZ, AxisX, AxisZ, Size, wet, floorY, crownY, pillars, (float[])_u.Clone(),
                PillarHalves(), RoofMinU, RoofMaxU, HalfWidth, Thickness, Dome, _hash);
        }
    }

    private static int FloorDiv(int v, int d) => (int)MathF.Floor(v / (float)d);
}
