using System;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Ranges;

namespace VoxelEngine.WorldGen.Alps;

/// <summary>What stands on a grassy ramp at one column: how far rock stands out of it, and what the column wears.</summary>
internal readonly record struct AlpineTurfColumn(float Lift, CraggySurface Surface);

/// <summary>
/// How a steep mountain slope wears its high meadow: long tongues of turf between ribs of rock, thinning out toward the
/// crest, broken by rows of tilted rock fins that slant across the slope like shark teeth and by bare streaks running
/// straight down it. Laid out on the slope's own coordinates (along its contour and down from its crest), so it follows
/// the shape and never lies on it as blotches. Shared by the alpine regions (<see cref="AlpineShape"/>) and the great
/// ranges that carry meadows (<see cref="TrailRanges"/>). Pure, safe on any thread.
/// </summary>
internal static class AlpineTurf
{
    /// <summary>The turf itself, green on its sides too, so a steep ramp seen from below is as green as from above, and what
    /// a streak worn into it shows.</summary>
    internal static readonly ushort TurfBlock = ContentRegistry.RequireBlock("alpine_turf").Id;
    internal static readonly ushort PaleBlock = ContentRegistry.RequireBlock("limestone").Id;

    private static FastNoiseLite _patch = null!;

    static AlpineTurf() => Reseed();

    /// <summary>Builds the noise from the current seed (<see cref="AlpineRegions.Reseed"/>).</summary>
    internal static void Reseed() => _patch = TerrainNoise.MakeNoise(AlpineConfig.PatchSeedOffset, 1f);

    /// <summary>The slope's dress <paramref name="along"/> blocks along its contour and <paramref name="down"/> blocks down
    /// from its crest, <paramref name="share"/> (0..1) of the way up; <paramref name="salt"/> tells slopes apart.</summary>
    internal static AlpineTurfColumn At(float along, float down, float share, int salt)
    {
        var fin = Fin(along, down, share, salt);
        if (fin > 1f) return new AlpineTurfColumn(fin, CraggySurface.Bare);

        var own = 61.7f * salt;
        var high = MathUtils.SmoothStep(0.5f, 1f, share);
        // Ribs of rock run down between the tongues of grass, closer and longer the higher
        var rib = _patch.GetNoise(along / 31f + own, down / 190f) + 0.22f * _patch.GetNoise(along / 7f - own, down / 46f);
        var bareFrom = MathUtils.Lerp(0.86f, 0.3f, high);
        if (rib > bareFrom)
            return new AlpineTurfColumn(MathF.Min(5f, 15f * (rib - bareFrom)) + fin, CraggySurface.Bare);

        // Bare streaks where water and stones run straight down
        var streak = _patch.GetNoise(along / 11f + own, down / 105f + 300f);
        if (streak > MathUtils.Lerp(0.8f, 0.66f, high))
            return new AlpineTurfColumn(fin, streak > 0.86f ? CraggySurface.Loose : CraggySurface.Pale);
        return new AlpineTurfColumn(fin, CraggySurface.Turf);
    }

    /// <summary>0..1 how densely the stand of trees at (x, z) grows: woods with clearings between them.</summary>
    internal static float WoodAt(float x, float z) => MathUtils.SmoothStep(-0.25f, 0.2f, _patch.GetNoise(x / 85f, z / 85f + 7000f));

    /// <summary>Whether a patch of flowers lies at (x, z), and through <paramref name="kind"/> (0..1) which.</summary>
    internal static bool FlowerPatch(float x, float z, out float kind)
    {
        kind = MathUtils.Clamp01(0.5f + 0.75f * _patch.GetNoise(x / 90f + 4000f, z / 90f));
        return _patch.GetNoise(x / 13f - 4000f, z / 13f) > 0.45f;
    }

    // How far a row of tilted slabs stands out of the slope: it rises gently away from the slope above, ends in a sheer
    // drop below, and climbs along its length to a point before it breaks off
    private static float Fin(float along, float down, float share, int salt)
    {
        var across = (down + AlpineConfig.FinSlant * along) / AlpineConfig.FinSpacing;
        var row = (int)MathF.Floor(across);
        var into = (across - row) * AlpineConfig.FinSpacing;
        if (into >= AlpineConfig.FinThickness) return 0f;
        var hash = SplitMix64.Hash(row, salt, WorldGenerationConfig.Seed ^ AlpineConfig.Salt);
        var length = (along - AlpineConfig.FinSlant * down) / AlpineConfig.FinLength + SplitMix64.Unit(hash, 1);
        var chance = MathUtils.Lerp(AlpineConfig.FinLowChance, AlpineConfig.FinHighChance, share);
        return Tooth(length, hash, chance, AlpineConfig.FinMinRise, AlpineConfig.FinMaxRise)
               * (0.25f + 0.75f * into / AlpineConfig.FinThickness);
    }

    /// <summary>The height of a row of shark teeth at <paramref name="length"/> (teeth along the row): each climbs slowly to
    /// a point and breaks off, and a share of 1 - <paramref name="chance"/> of them is missing.</summary>
    internal static float Tooth(float length, ulong hash, float chance, float min, float max)
    {
        var tooth = (int)MathF.Floor(length);
        var at = length - tooth;
        var own = SplitMix64.Mix(hash + (ulong)tooth * 0x9E3779B97F4A7C15UL);
        if (SplitMix64.Unit(own, 1) >= chance) return 0f;
        const float point = 0.84f;
        var climb = at < point ? at / point : (1f - at) / (1f - point);
        return climb * MathUtils.Lerp(min, max, SplitMix64.Unit(own, 2));
    }
}
