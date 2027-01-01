using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Shapes;
using VoxelEngine.WorldGen.Spires;

namespace VoxelEngine.WorldGen.Scorch;

/// <summary>
/// Where the scorchlands' sculpted forms stand. One candidate per <see cref="ScorchConfig.FormCellBlocks"/> cell; the
/// district at its center (<see cref="ScorchDistricts.KindAt"/>) decides what it holds: a forest of leaning obsidian
/// shards in the Shards district, a few on the Ridged crests and lone ones in the Dunes, tilted basalt slabs in the
/// Slabs district and here and there on the Shattered and Fissured ground, floating rocks over the Cratered district and
/// now and then elsewhere. Each form stands within <see cref="ScorchConfig.FormSpread"/> of the center, only where the
/// strength (<see cref="ScorchStrength.At"/>) is at least <see cref="ScorchConfig.FormMinStrength"/> and no surface
/// water lies, on the scorched ground there (<see cref="ScorchRelief.GroundAt"/>), and under the terrain ceiling. The
/// verdict reads the column functions only, never <see cref="Chunks.ColumnCache"/>, so the column pass
/// (<see cref="ScorchColumns"/>) and the structures that keep clear of the forms (<see cref="Meets"/>) can both ask
/// for it. A pure function of the cell and the seed, cached per cell.
/// </summary>
internal static class ScorchForms
{
    private const int Salt = 0x5343464F; // "SCFO"

    /// <summary>The farthest any cell of a set's forms lies from its cell's center.</summary>
    internal static readonly int Reach = (int)MathF.Ceiling(ScorchConfig.FormSpread + MathF.Max(MathF.Max(
        ScorchConfig.ShardMaxLeanShare * ScorchConfig.ShardMaxHeight
        + ScorchConfig.ShardMaxRadius * ScorchConfig.ShardStretch * 1.4f
        * (1f + SpireConfig.LobeAmplitude + SpireConfig.LedgeJitter),
        ScorchConfig.SlabMaxHalfLength + ScorchConfig.SlabMaxHalfWidth + ScorchConfig.SlabMaxHalfThickness),
        ScorchConfig.RockMaxRadius * (1f + FloatingRock.LobeAmplitude))) + 2;

    private static readonly GenerationalCache<(int X, int Z), ScorchFormSet?> Cache =
        new(ScorchConfig.FormCacheCapacity, ScorchConfig.FormCacheGenerations);

    private static readonly Func<(int X, int Z), ScorchFormSet?> BuildFor = Build;

    /// <summary>Drops every cached verdict. Only for <see cref="WorldSeed.Apply"/>, while no worldgen thread runs.</summary>
    internal static void ResetCache() => Cache.Clear();

    /// <summary>The cached forms of cell (<paramref name="gx"/>, <paramref name="gz"/>), or null where it has none.</summary>
    internal static ScorchFormSet? SetAt(int gx, int gz) =>
        ScorchStrength.Active ? Cache.GetOrAdd((gx, gz), BuildFor) : null;

    /// <summary>Adds to <paramref name="into"/> every set whose box meets the inclusive world box; false when none does.</summary>
    internal static bool SetsMeeting(int minX, int minZ, int maxX, int maxZ, List<ScorchFormSet> into)
    {
        if (!ScorchStrength.Active) return false;
        var found = false;
        const int cell = ScorchConfig.FormCellBlocks;
        for (var gx = FloorDiv(minX - Reach, cell); gx <= FloorDiv(maxX + Reach, cell); gx++)
        for (var gz = FloorDiv(minZ - Reach, cell); gz <= FloorDiv(maxZ + Reach, cell); gz++)
        {
            if (SetAt(gx, gz) is not { } set || !set.Meets(minX, minZ, maxX, maxZ)) continue;
            into.Add(set);
            found = true;
        }
        return found;
    }

    /// <summary>Whether any form's box meets the inclusive world box (a ruin or a tower keeps clear of them).</summary>
    internal static bool Meets(int minX, int minZ, int maxX, int maxZ)
    {
        if (!ScorchStrength.Active) return false;
        const int cell = ScorchConfig.FormCellBlocks;
        for (var gx = FloorDiv(minX - Reach, cell); gx <= FloorDiv(maxX + Reach, cell); gx++)
        for (var gz = FloorDiv(minZ - Reach, cell); gz <= FloorDiv(maxZ + Reach, cell); gz++)
            if (SetAt(gx, gz)?.Meets(minX, minZ, maxX, maxZ) == true) return true;
        return false;
    }

    /// <summary>The uncached verdict of a cell (see the class summary).</summary>
    internal static ScorchFormSet? Build((int X, int Z) cell)
    {
        const int size = ScorchConfig.FormCellBlocks;
        var hash = SplitMix64.Hash(cell.X, cell.Z, WorldGenerationConfig.Seed ^ Salt);
        var cx = (cell.X + 0.2f + 0.6f * SplitMix64.Unit(hash, 0)) * size;
        var cz = (cell.Z + 0.2f + 0.6f * SplitMix64.Unit(hash, 1)) * size;
        if (ScorchStrength.At(cx, cz) < ScorchConfig.FormMinStrength) return null;

        var (shards, slabs, rocks) = Counts(ScorchDistricts.KindAt(cx, cz), hash);
        if (shards + slabs + rocks == 0) return null;
        var shardList = new List<SweptForm>();
        var slabList = new List<TiltedSlab>();
        var rockList = new List<FloatingRock>();
        var index = 0;
        for (var k = 0; k < shards; k++, index++)
            if (Spot(cx, cz, hash, index, out var x, out var z, out var ground, out var h) && Shard(x, z, ground, h) is { } s)
                shardList.Add(s);
        for (var k = 0; k < slabs; k++, index++)
            if (Spot(cx, cz, hash, index, out var x, out var z, out var ground, out var h) && Slab(x, z, ground, h) is { } s)
                slabList.Add(s);
        for (var k = 0; k < rocks; k++, index++)
            if (Spot(cx, cz, hash, index, out var x, out var z, out var ground, out var h) && Rock(x, z, ground, h) is { } r)
                rockList.Add(r);
        if (shardList.Count + slabList.Count + rockList.Count == 0) return null;
        return new ScorchFormSet(shardList.ToArray(), slabList.ToArray(), rockList.ToArray());
    }

    // How many shards, slabs and rocks a cell of the district rolls
    private static (int Shards, int Slabs, int Rocks) Counts(ScorchDistrict kind, ulong hash)
    {
        var u = SplitMix64.Unit(hash, 2);
        var v = SplitMix64.Unit(hash, 3);
        return kind switch
        {
            ScorchDistrict.Shards => (3 + (int)(u * 5f), 0, v < 0.2f ? 1 : 0),
            ScorchDistrict.Ridged => (u < 0.6f ? 1 + (int)(v * 3f) : 0, 0, 0),
            ScorchDistrict.Slabs => (0, 2 + (int)(u * 4f), v < 0.2f ? 1 : 0),
            ScorchDistrict.Shattered => (0, u < 0.45f ? 1 : 0, v < 0.3f ? 1 : 0),
            ScorchDistrict.Cratered => (0, 0, u < 0.6f ? 1 + (int)(v * 2f) : 0),
            ScorchDistrict.Fissured => (0, u < 0.3f ? 1 : 0, v < 0.2f ? 1 : 0),
            ScorchDistrict.Sinkholes => (u < 0.2f ? 1 : 0, 0, v < 0.2f ? 1 : 0),
            _ => (u < 0.5f ? 1 + (int)(v * 2f) : 0, 0, 0),
        };
    }

    // The k-th form's base column round the center, its ground and its own hash: false where the strength is too low
    // or surface water lies
    private static bool Spot(float cx, float cz, ulong hash, int k, out float x, out float z, out int ground, out ulong formHash)
    {
        formHash = SplitMix64.Mix(hash + (ulong)(k + 1) * 0x9E3779B97F4A7C15UL);
        var (sin, cos) = MathF.SinCos(SplitMix64.Unit(formHash, 0) * MathF.Tau);
        var r = ScorchConfig.FormSpread * MathF.Sqrt(SplitMix64.Unit(formHash, 1));
        x = MathF.Floor(cx + cos * r) + 0.5f;
        z = MathF.Floor(cz + sin * r) + 0.5f;
        ground = 0;
        if (ScorchStrength.At(x, z) < ScorchConfig.FormMinStrength) return false;
        if (TerrainGenerator.SurfaceWaterWeight(x, z) > 0f) return false;
        ground = (int)MathF.Floor(ScorchRelief.GroundAt(x, z));
        return true;
    }

    private static int Ceiling => (int)WorldGenerationConfig.DynamicReliefCeilingHeight - ScorchConfig.CeilingClearance;

    // A leaning obsidian needle rising from a little under the ground, cut down to fit under the ceiling
    private static SweptForm? Shard(float x, float z, int ground, ulong hash)
    {
        var height = (int)MathUtils.Lerp(ScorchConfig.ShardMinHeight, ScorchConfig.ShardMaxHeight,
            MathF.Pow(SplitMix64.Unit(hash, 2), 1.3f));
        var baseY = ground - 2;
        height = Math.Min(height, Ceiling - baseY);
        if (height < ScorchConfig.ShardMinHeight) return null;
        var radius = MathUtils.Lerp(ScorchConfig.ShardMinRadius, ScorchConfig.ShardMaxRadius, SplitMix64.Unit(hash, 3));
        var (sin, cos) = MathF.SinCos(SplitMix64.Unit(hash, 4) * MathF.Tau);
        var lean = ScorchConfig.ShardMaxLeanShare * height * SplitMix64.Unit(hash, 5);
        return new SweptForm(x, z, baseY, height, cos * lean, sin * lean, Curve: 1.2f, BaseRadius: radius,
            TipRadius: 0.25f, Taper: 0.8f, Skirt: 0.35f, AxisX: cos, AxisZ: sin, BaseStretch: 1f,
            Stretch: ScorchConfig.ShardStretch, Hash: hash);
    }

    // A basalt slab with its low end buried and its high end raised over the ground
    private static TiltedSlab? Slab(float x, float z, int ground, ulong hash)
    {
        var halfLength = MathUtils.Lerp(ScorchConfig.SlabMinHalfLength, ScorchConfig.SlabMaxHalfLength, SplitMix64.Unit(hash, 2));
        var halfWidth = MathUtils.Lerp(ScorchConfig.SlabMinHalfWidth, ScorchConfig.SlabMaxHalfWidth, SplitMix64.Unit(hash, 3));
        var halfThickness = MathUtils.Lerp(ScorchConfig.SlabMinHalfThickness, ScorchConfig.SlabMaxHalfThickness,
            SplitMix64.Unit(hash, 4));
        var pitch = MathUtils.Lerp(ScorchConfig.SlabMinPitch, ScorchConfig.SlabMaxPitch, SplitMix64.Unit(hash, 5));
        var yaw = SplitMix64.Unit(hash, 6) * MathF.Tau;
        var rise = halfLength * MathF.Sin(pitch);
        var centerY = ground + rise * (1f - 2f * ScorchConfig.SlabBuryShare);
        var slab = new TiltedSlab(x, centerY, z, yaw, pitch, halfLength, halfWidth, halfThickness, ScorchConfig.SlabJag, hash);
        return slab.Bounds.MaxY > Ceiling ? null : slab;
    }

    // A torn-off rock hovering over the ground, its keel's point well clear of it
    private static FloatingRock? Rock(float x, float z, int ground, ulong hash)
    {
        var radius = MathUtils.Lerp(ScorchConfig.RockMinRadius, ScorchConfig.RockMaxRadius, SplitMix64.Unit(hash, 2));
        var keel = MathUtils.Lerp(ScorchConfig.RockMinKeelShare, ScorchConfig.RockMaxKeelShare, SplitMix64.Unit(hash, 3));
        var hover = MathUtils.Lerp(ScorchConfig.RockMinHover, ScorchConfig.RockMaxHover, SplitMix64.Unit(hash, 4));
        var centerY = ground + (int)MathF.Ceiling(hover + radius * keel);
        var rock = new FloatingRock(x, centerY, z, radius, ScorchConfig.RockDomeShare, keel, hash);
        return rock.Top > Ceiling ? null : rock;
    }

    private static int FloorDiv(int a, int b) => (int)MathF.Floor(a / (float)b);
}
