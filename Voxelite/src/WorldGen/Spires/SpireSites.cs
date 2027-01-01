using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Funky;
using VoxelEngine.WorldGen.Ranges;
using VoxelEngine.WorldGen.Water;

namespace VoxelEngine.WorldGen.Spires;

/// <summary>
/// Where a Dynamic world's funky spires stand. One candidate per <see cref="SpireConfig.ClusterCellBlocks"/> cell,
/// rolled with <see cref="SpireConfig.ClusterChance"/>, is a cluster when its center lies in temperate or dry grassland
/// or hill country (forest, steppe or savanna below the snow line, off an extreme range's bare body, away from the
/// Charred line and every excluded footprint, out of the spawn clearing). Its forms (<see cref="SweptForm"/>: horns,
/// columns, crests) stand round the center wherever their own footprint is dry, not too steep and low enough for their
/// height. Water does not decide where a cluster stands: a cluster that happens to have a river or lake within
/// <see cref="SpireConfig.WaterSearchRadius"/> rolls <see cref="SpireConfig.FallChance"/> for a fall, and then its
/// first form is a horn standing on the bank and leaning out over the water, whose fall <see cref="SpireFalls"/> judges.
/// <para>
/// The verdict reads only the column functions (<see cref="TerrainGenerator.LandHeight"/>, the biome, the water
/// weights), never <see cref="ColumnCache"/> or <see cref="TerrainGenerator.Compute"/>, so the column pass that folds the
/// forms in (<see cref="SpireColumns"/>) can ask for it. A pure function of the cell and the seed, cached per cell.
/// </para>
/// </summary>
internal static class SpireSites
{
    private const int Salt = 0x53504952; // "SPIR"

    /// <summary>The farthest any cell of a cluster lies from its center: the water search or the form spread, plus
    /// the longest lean and the widest skirted, stretched, bulged section.</summary>
    internal static readonly int Reach = (int)MathF.Ceiling(
        MathF.Max(SpireConfig.WaterSearchRadius, SpireConfig.FormMaxSpread) + SpireConfig.HornMaxLean
        + SpireConfig.HornMaxRadius * (1f + SpireConfig.HornSkirt) * SpireConfig.HornMaxStretch
        * (1f + SpireConfig.LobeAmplitude + SpireConfig.LedgeJitter)) + 3;

    private static readonly GenerationalCache<(int X, int Z), SpireCluster> Cache =
        new(SpireConfig.CacheCapacity, SpireConfig.CacheGenerations);

    private static readonly Func<(int X, int Z), SpireCluster> BuildFor = Build;

    /// <summary>Whether spires generate at all: a Dynamic world with the feature on.</summary>
    internal static bool Active => SpireConfig.Enabled > 0f && WorldSeed.Profile == WorldGenProfile.Dynamic;

    /// <summary>Drops every cached verdict. Only for <see cref="WorldSeed.Apply"/>, while no worldgen thread runs.</summary>
    internal static void ResetCache() => Cache.Clear();

    /// <summary>The cached cluster of cell (<paramref name="gx"/>, <paramref name="gz"/>), <see cref="SpireCluster.None"/>
    /// where it has none.</summary>
    internal static SpireCluster ClusterAt(int gx, int gz) => Active ? Cache.GetOrAdd((gx, gz), BuildFor) : SpireCluster.None;

    /// <summary>The cells of every cluster whose box can meet the inclusive world box.</summary>
    internal static IEnumerable<(int X, int Z)> CellsNear(int minX, int minZ, int maxX, int maxZ)
    {
        if (!Active) yield break;
        const int cell = SpireConfig.ClusterCellBlocks;
        for (var gx = FloorDiv(minX - Reach, cell); gx <= FloorDiv(maxX + Reach, cell); gx++)
        for (var gz = FloorDiv(minZ - Reach, cell); gz <= FloorDiv(maxZ + Reach, cell); gz++)
            yield return (gx, gz);
    }

    /// <summary>Adds to <paramref name="into"/> every form whose box meets the inclusive world box; false when none does.</summary>
    internal static bool FormsMeeting(int minX, int minZ, int maxX, int maxZ, List<SweptForm> into)
    {
        var found = false;
        foreach (var cell in CellsNear(minX, minZ, maxX, maxZ))
        {
            var cluster = ClusterAt(cell.X, cell.Z);
            if (!cluster.Meets(minX, minZ, maxX, maxZ)) continue;
            foreach (var form in cluster.Forms)
            {
                var (a, b, c, d) = form.Box;
                if (c < minX || a > maxX || d < minZ || b > maxZ) continue;
                into.Add(form);
                found = true;
            }
        }
        return found;
    }

    /// <summary>Whether any cluster's box meets the inclusive world box (an ordinary waterfall stays clear of them).</summary>
    internal static bool Meets(int minX, int minZ, int maxX, int maxZ)
    {
        foreach (var cell in CellsNear(minX, minZ, maxX, maxZ))
            if (ClusterAt(cell.X, cell.Z).Meets(minX, minZ, maxX, maxZ)) return true;
        return false;
    }

    /// <summary>The uncached verdict of a cell (see the class summary).</summary>
    internal static SpireCluster Build((int X, int Z) cell)
    {
        const int size = SpireConfig.ClusterCellBlocks;
        const int margin = SpireConfig.ClusterCellMargin;
        var hash = SplitMix64.Hash(cell.X, cell.Z, WorldGenerationConfig.Seed ^ Salt);
        if (SplitMix64.Unit(hash, 0) >= SpireConfig.ClusterChance) return SpireCluster.None;

        const int span = size - 2 * margin;
        var cx = cell.X * size + margin + SplitMix64.Unit(hash, 1) * span;
        var cz = cell.Z * size + margin + SplitMix64.Unit(hash, 2) * span;
        if (!HoldsCluster(cx, cz)) return SpireCluster.None;

        var forms = new List<SweptForm>(SpireConfig.MaxForms);
        var hasFall = false;
        int dirX = 0, dirZ = 0;
        // Measured on the real columns (computed without any spire or fall, so this verdict cannot recurse)
        var probe = new WaterfallProbe();
        if (TryNearestWater(cx, cz, probe, out var wetX, out var wetZ) && SplitMix64.Unit(hash, 3) < SpireConfig.FallChance)
        {
            Cardinal(wetX + 0.5f - cx, wetZ + 0.5f - cz, hash, out dirX, out dirZ);
            if (TryFallHorn(probe, wetX, wetZ, dirX, dirZ, hash, out var horn))
            {
                forms.Add(horn);
                hasFall = true;
            }
        }

        var count = SpireConfig.MinForms
                    + Math.Min(SpireConfig.MaxForms - SpireConfig.MinForms,
                        (int)(SplitMix64.Unit(hash, 4) * (SpireConfig.MaxForms - SpireConfig.MinForms + 1)));
        var angle0 = SplitMix64.Unit(hash, 5) * MathF.Tau;
        for (var i = forms.Count; i < count; i++)
        {
            var formHash = SplitMix64.Hash(cell.X, cell.Z, (int)(hash >> 32) ^ (i * 7919 + 1));
            var angle = angle0 + i * MathF.Tau / count + (SplitMix64.Unit(formHash, 0) - 0.5f) * 0.8f;
            var spread = MathUtils.Lerp(SpireConfig.FormMinSpread, SpireConfig.FormMaxSpread, SplitMix64.Unit(formHash, 1));
            // The first form of a cluster without a fall is a horn, so every cluster has its signature piece
            var kind = i == 0 && !hasFall ? FormKind.Horn : (FormKind)(int)(SplitMix64.Unit(formHash, 2) * 3f);
            if (TryForm(kind, cx + MathF.Cos(angle) * spread, cz + MathF.Sin(angle) * spread, formHash, out var form))
                forms.Add(form);
        }
        return forms.Count == 0 ? SpireCluster.None : new SpireCluster(cx, cz, forms.ToArray(), hasFall, dirX, dirZ);
    }

    private enum FormKind { Horn, Column, Crest }

    // The center's gates: land a cluster may stand in at all
    private static bool HoldsCluster(float cx, float cz)
    {
        const float clear = SpireConfig.SpawnClearRadius;
        if (cx * cx + cz * cz < clear * clear) return false;
        if (TerrainGenerator.BiomeAt(cx, cz) is not (Biome.Forest or Biome.Steppe or Biome.Savanna)) return false;
        if (TerrainGenerator.ColdWeight(cx, cz) >= WorldGenerationConfig.SnowColdThreshold) return false;
        if (ExtremeRanges.FunkShare(cx, cz) < 0.5f) return false;
        if (WaterfallSites.NearLavaRivers(cx, cz)) return false;
        if (FeatureExclusion.IntersectsDisc((int)cx, (int)cz, Reach)) return false;
        if (RangeSites.IsNear(cx, cz, Reach)) return false;
        // Out of the funky terrain's patches, so the two never pile up on one hill
        const int spread = (int)SpireConfig.FormMaxSpread;
        return !FunkyTerrain.Reshapes((int)cx - spread, (int)cz - spread, (int)cx + spread, (int)cz + spread,
            SpireConfig.FunkySampleBlocks);
    }

    /// <summary>
    /// The nearest river or lake column within <see cref="SpireConfig.WaterSearchRadius"/> of (cx, cz) that really holds
    /// water (the sea does not count): whether a cluster there stands by water. The water fields are scanned on a
    /// <see cref="SpireConfig.WaterSearchStep"/> grid, and the nearest few hits are confirmed on the real columns
    /// (<paramref name="probe"/>), since a river dries into a wash as the land climbs.
    /// </summary>
    internal static bool TryNearestWater(float cx, float cz, WaterfallProbe probe, out int wetX, out int wetZ)
    {
        wetX = wetZ = 0;
        var hits = new List<(float D2, int X, int Z)>();
        const float radius = SpireConfig.WaterSearchRadius;
        const float step = SpireConfig.WaterSearchStep;
        for (var dx = -radius; dx <= radius; dx += step)
        for (var dz = -radius; dz <= radius; dz += step)
        {
            var d2 = dx * dx + dz * dz;
            if (d2 > radius * radius) continue;
            int x = (int)MathF.Floor(cx + dx), z = (int)MathF.Floor(cz + dz);
            if (TerrainGenerator.SurfaceWaterWeight(x, z) < WorldGenerationConfig.WaterBodyThreshold) continue;
            hits.Add((d2, x, z));
        }
        hits.Sort(static (a, b) => a.D2.CompareTo(b.D2));
        for (var i = 0; i < Math.Min(hits.Count, SpireConfig.WaterConfirmations); i++)
        {
            if (probe.LevelAt(hits[i].X, hits[i].Z) == WaterBodies.NoWater) continue;
            (wetX, wetZ) = (hits[i].X, hits[i].Z);
            return true;
        }
        return false;
    }

    // The cardinal step closest to (dx, dz); a hashed one when the water is the center itself
    private static void Cardinal(float dx, float dz, ulong hash, out int x, out int z)
    {
        if (MathF.Abs(dx) < 0.5f && MathF.Abs(dz) < 0.5f)
        {
            var k = (int)(SplitMix64.Unit(hash, 6) * 4f) & 3;
            (x, z) = k switch { 0 => (1, 0), 1 => (0, 1), 2 => (-1, 0), _ => (0, -1) };
            return;
        }
        (x, z) = MathF.Abs(dx) >= MathF.Abs(dz) ? (Math.Sign(dx), 0) : (0, Math.Sign(dz));
    }

    // The horn a fall pours off: from the water point walk back against the fall's direction to the bank, put the
    // horn's front TipOverWater columns past it over the water, and its base a lean behind on dry land
    private static bool TryFallHorn(WaterfallProbe probe, int wetX, int wetZ, int dirX, int dirZ, ulong hash,
        out SweptForm horn)
    {
        horn = default;
        var bank = -1;
        for (var k = 0; k <= (int)SpireConfig.WaterSearchRadius; k++)
        {
            if (probe.LevelAt(wetX - k * dirX, wetZ - k * dirZ) != WaterBodies.NoWater) continue;
            bank = k;
            break;
        }
        if (bank < 0) return false;

        var frontX = wetX - (bank - SpireConfig.TipOverWater) * dirX + 0.5f;
        var frontZ = wetZ - (bank - SpireConfig.TipOverWater) * dirZ + 0.5f;
        var lean = MathUtils.Lerp(SpireConfig.HornMinLean, SpireConfig.HornMaxLean, SplitMix64.Unit(hash, 7));
        var tip = MathUtils.Lerp(SpireConfig.HornMinTip, SpireConfig.HornMaxTip, SplitMix64.Unit(hash, 8));
        var stretch = MathUtils.Lerp(SpireConfig.HornMinStretch, SpireConfig.HornMaxStretch, SplitMix64.Unit(hash, 9));
        // The spine ends a stretched tip radius short of the front, and the base a lean behind that
        var back = lean + tip * stretch;
        return TryShape(FormKind.Horn, frontX - back * dirX, frontZ - back * dirZ, lean * dirX, lean * dirZ, tip, stretch,
            hash, out horn);
    }

    // A form of the kind at a base, its lean and section rolled from its hash
    private static bool TryForm(FormKind kind, float x, float z, ulong hash, out SweptForm form)
    {
        var heading = SplitMix64.Unit(hash, 10) * MathF.Tau;
        var (hx, hz) = (MathF.Cos(heading), MathF.Sin(heading));
        float lean, tip, stretch;
        switch (kind)
        {
            case FormKind.Horn:
                lean = MathUtils.Lerp(SpireConfig.HornMinLean, SpireConfig.HornMaxLean, SplitMix64.Unit(hash, 11));
                tip = MathUtils.Lerp(SpireConfig.HornMinTip, SpireConfig.HornMaxTip, SplitMix64.Unit(hash, 12));
                stretch = MathUtils.Lerp(SpireConfig.HornMinStretch, SpireConfig.HornMaxStretch, SplitMix64.Unit(hash, 13));
                break;
            case FormKind.Column:
                lean = SpireConfig.ColumnMaxLean * SplitMix64.Unit(hash, 11);
                tip = 0f;
                stretch = MathUtils.Lerp(1f, SpireConfig.ColumnMaxStretch, SplitMix64.Unit(hash, 13));
                break;
            default:
                lean = MathUtils.Lerp(SpireConfig.CrestMinLean, SpireConfig.CrestMaxLean, SplitMix64.Unit(hash, 11));
                tip = SpireConfig.CrestTip;
                stretch = MathUtils.Lerp(SpireConfig.CrestMinStretch, SpireConfig.CrestMaxStretch, SplitMix64.Unit(hash, 13));
                break;
        }
        return TryShape(kind, x, z, hx * lean, hz * lean, tip, stretch, hash, out form);
    }

    // The form's footprint gates and its height, then the form itself
    private static bool TryShape(FormKind kind, float x, float z, float leanX, float leanZ, float tip, float stretch,
        ulong hash, out SweptForm form)
    {
        form = default;
        var size = SplitMix64.Unit(hash, 14);
        float radius, skirt, taper, curve;
        int minHeight, maxHeight;
        switch (kind)
        {
            case FormKind.Horn:
                radius = MathUtils.Lerp(SpireConfig.HornMinRadius, SpireConfig.HornMaxRadius, size);
                (skirt, taper, curve) = (SpireConfig.HornSkirt, SpireConfig.HornTaper, SpireConfig.HornCurve);
                (minHeight, maxHeight) = (SpireConfig.HornMinHeight, SpireConfig.HornMaxHeight);
                break;
            case FormKind.Column:
                radius = MathUtils.Lerp(SpireConfig.ColumnMinRadius, SpireConfig.ColumnMaxRadius, size);
                tip = radius * SpireConfig.ColumnTopShare;
                (skirt, taper, curve) = (SpireConfig.ColumnSkirt, 1f, 1f);
                (minHeight, maxHeight) = (SpireConfig.ColumnMinHeight, SpireConfig.ColumnMaxHeight);
                break;
            default:
                radius = MathUtils.Lerp(SpireConfig.CrestMinRadius, SpireConfig.CrestMaxRadius, size);
                (skirt, taper, curve) = (SpireConfig.CrestSkirt, SpireConfig.HornTaper, SpireConfig.CrestCurve);
                (minHeight, maxHeight) = (SpireConfig.CrestMinHeight, SpireConfig.CrestMaxHeight);
                break;
        }

        // The base stands on dry land whose footprint is neither in water nor too steep, nor near the sea
        if (TerrainGenerator.SurfaceWaterWeight(x, z) >= WorldGenerationConfig.WaterBodyThreshold) return false;
        if (TerrainGenerator.BiomeAt(x, z) is Biome.Ocean or Biome.Desert or Biome.Charred or Biome.Beach)
            return false;
        var rim = radius * (1f + skirt);
        TerrainSites.RimRange(x, z, rim, TerrainGenerator.LandHeightAt, out var min, out var max);
        if (max - min > SpireConfig.MaxGroundSpread) return false;
        if (min < WorldGenerationConfig.SeaLevel + SpireConfig.MinGroundAboveSea) return false;

        var baseY = (int)TerrainGenerator.LandHeightAt(x, z);
        var rolled = minHeight + (int)(SplitMix64.Unit(hash, 15) * (maxHeight - minHeight + 1));
        var room = (int)WorldGenerationConfig.DynamicReliefCeilingHeight - SpireConfig.CeilingClearance - baseY;
        var height = Math.Min(rolled, room);
        if (height < rolled * SpireConfig.MinHeightShare) return false;

        // The section's long axis: along the lean for a horn (a blade seen side on), across it for a crest (a wall
        // overhanging its front), any heading for a column
        var leanLength = MathF.Sqrt(leanX * leanX + leanZ * leanZ);
        float axisX, axisZ;
        if (leanLength > 1e-3f)
            (axisX, axisZ) = kind == FormKind.Crest
                ? (-leanZ / leanLength, leanX / leanLength)
                : (leanX / leanLength, leanZ / leanLength);
        else
            (axisX, axisZ) = (MathF.Cos(SplitMix64.Unit(hash, 16) * MathF.PI), MathF.Sin(SplitMix64.Unit(hash, 16) * MathF.PI));

        // A horn rises round and ends in a blade; a column and a crest keep their section all the way up
        var baseStretch = kind == FormKind.Horn ? 1f : stretch;
        form = new SweptForm(x, z, baseY, height, leanX, leanZ, curve, radius, tip, taper, skirt, axisX, axisZ, baseStretch,
            stretch, SplitMix64.Hash((int)x, (int)z, (int)hash));
        return true;
    }

    private static int FloorDiv(int v, int d) => (int)MathF.Floor(v / (float)d);
}
