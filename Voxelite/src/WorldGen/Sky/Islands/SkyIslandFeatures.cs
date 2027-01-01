using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Sky.Ground;
using VoxelEngine.WorldGen.Sky.Wonders;
using VoxelEngine.WorldGen.Sky.Wonders.Platforms;
using VoxelEngine.WorldGen.Structures;

namespace VoxelEngine.WorldGen.Sky.Islands;

/// <summary>
/// The feature an organic island carries (<see cref="SkyIslandFeature"/>): rolled with its plan, and built into its
/// finished land once that is known, which may refuse it (no level ground, a shore that would leak). To add one: give it
/// a value, a band of the roll in <see cref="Roll"/> and a case in <see cref="Build"/>. A feature that reshapes the body
/// itself, before it is built, belongs in <see cref="SkyIslandForms"/> as lobes and hollow tubes. Pure.
/// </summary>
internal static class SkyIslandFeatures
{
    private const int FeatureRoll = 50, OrchardSpotRoll = 51, LakeRoll = 60;

    // Of the free rolls the one that takes no island of the default seed that a visual example films a hamlet on
    private const int TerraceRoll = 67;

    /// <summary>What an island rolls. Its biome is not known yet, so an orchard may still be refused by it. A terrace has a roll of
    /// its own, asked only of the large islands that rolled nothing else.</summary>
    internal static SkyIslandFeature Roll(ulong hash, int tier, SkyIslandForm form, float size)
    {
        var rolled = RollShared(hash, tier, form, size);
        return rolled == SkyIslandFeature.None && size >= HangingPlatformConfig.TerraceMinReach && WorldFeatureConfig.WaystonesEnabled
            && SplitMix64.Unit(hash, TerraceRoll) < HangingPlatformConfig.TerraceChance ? SkyIslandFeature.Terrace : rolled;
    }

    private static SkyIslandFeature RollShared(ulong hash, int tier, SkyIslandForm form, float size)
    {
        var roll = SplitMix64.Unit(hash, FeatureRoll);
        if (tier < SkyIslandBodyConfig.Tiers - 1 && form is not SkyIslandForm.Shard)
        {
            if (roll < SkyIslandBodyConfig.LakeChance) return SkyIslandFeature.Lake;
            roll -= SkyIslandBodyConfig.LakeChance;
        }

        if (size >= SkyIslandBodyConfig.OrchardMinReach && roll < SkyIslandBodyConfig.OrchardChance) return SkyIslandFeature.Orchard;
        roll -= SkyIslandBodyConfig.OrchardChance;
        if (tier == SkyIslandBodyConfig.Tiers - 1 || form is SkyIslandForm.Shard) return SkyIslandFeature.None;

        if (roll < SkyWonderConfig.HollowChance)
            return size >= SkyWonderConfig.HollowMinReach ? SkyIslandFeature.Hollow : SkyIslandFeature.None;
        roll -= SkyWonderConfig.HollowChance;
        if (roll < SkyWonderConfig.GroveChance)
            return size >= SkyWonderConfig.GroveMinReach ? SkyIslandFeature.Grove : SkyIslandFeature.None;
        roll -= SkyWonderConfig.GroveChance;
        if (roll < SkyWonderConfig.FallsChance) return SkyIslandFeature.Falls;
        roll -= SkyWonderConfig.FallsChance;
        return roll < HangingPlatformConfig.Chance && size >= HangingPlatformConfig.MinReach ? SkyIslandFeature.Platform : SkyIslandFeature.None;
    }

    /// <summary>How far a feature may hang under its island's land.</summary>
    internal static int HangOf(SkyIslandFeature feature) => feature switch
    {
        SkyIslandFeature.Grove => SkyWonderConfig.GroveHang,
        SkyIslandFeature.Falls => SkyWonderConfig.FallMaxLength,
        SkyIslandFeature.Platform or SkyIslandFeature.Terrace => HangingPlatformConfig.Hang,
        _ => 0,
    };

    /// <summary>Whether the sky people built under an island of <paramref name="feature"/> (<see cref="HangingPlatforms"/>).</summary>
    internal static bool HangsDecks(SkyIslandFeature feature) => feature is SkyIslandFeature.Platform or SkyIslandFeature.Terrace;

    /// <summary>The land with the plan's feature built in, or the land itself where it has none or refuses it; land that rolled
    /// none may hold a pond (<see cref="SkyPonds"/>), which is no feature.</summary>
    internal static SkyIslandBody Build(SkyIslandPlan plan, SkyIslandBody land) => plan.Rolled switch
    {
        SkyIslandFeature.Lake => BuildLake(plan, land) ?? land,
        SkyIslandFeature.Orchard => BuildOrchard(plan, land) ?? land,
        SkyIslandFeature.Hollow => HollowCarver.TryCarve(plan, land) ?? land,
        SkyIslandFeature.Grove => BuildGrove(plan, land),
        SkyIslandFeature.Falls => FallDigger.TryDig(plan, land) ?? land,
        SkyIslandFeature.Platform or SkyIslandFeature.Terrace => HangingSiteSearch.TryHang(plan, land) ?? land,
        _ => SkyPonds.TryDig(plan, land) ?? land,
    };

    // A grove hangs from the land as it is (SkyGrowths grows it), but not under a ruin
    private static SkyIslandBody BuildGrove(SkyIslandPlan plan, SkyIslandBody land)
    {
        var island = SkyIsland.Of(plan);
        return RuinPlacement.SkyRuinRolls(island, RuinPlacement.SkyHash(island)) ? land : land.With(SkyIslandFeature.Grove, plan.X, plan.Z, []);
    }

    // A square pool sunk into a level spot of a meadow, its surface level with the middle and a curb at least as high
    // all round it
    private static SkyIslandBody? BuildOrchard(SkyIslandPlan plan, SkyIslandBody land)
    {
        const int half = SkyIslandConfig.OrchardPoolHalf;
        if (land.Biome != SkyBiome.Meadow) return null;
        if (SkyIslandGround.PickLevel(land, half + 2, 2, SplitMix64.Mix(plan.Hash + OrchardSpotRoll)) is not { } spot) return null;

        land.TryTop(spot.X, spot.Z, out var middle);
        var level = middle.Top;
        var tops = new Dictionary<(int, int), SkySpan>();
        for (var dx = -half - 1; dx <= half + 1; dx++)
        for (var dz = -half - 1; dz <= half + 1; dz++)
        {
            land.TryTop(spot.X + dx, spot.Z + dz, out var span);
            var pool = Math.Abs(dx) <= half && Math.Abs(dz) <= half;
            var top = pool ? level - SkyIslandConfig.OrchardPoolDepth : Math.Max(span.Top, level);
            if (span.Bottom >= top) return null;
            tops[(spot.X + dx, spot.Z + dz)] = new SkySpan(span.Bottom, (short)top, (short)(pool ? level : top));
        }

        return Sealed(land.With(SkyIslandFeature.Orchard, spot.X, spot.Z, tops), tops);
    }

    // A lake in the land's own top: a wandering outline, a floor deepest in the middle, and a bank that eases from the
    // shore into the land round it
    private static SkyIslandBody? BuildLake(SkyIslandPlan plan, SkyIslandBody land)
    {
        for (var attempt = 0; attempt < SkyIslandBodyConfig.LakeTries; attempt++)
        {
            var hash = SplitMix64.Mix(plan.Hash + (ulong)(LakeRoll + attempt));
            var angle = SplitMix64.Unit(hash, 0) * MathF.Tau;
            var away = MathF.Sqrt(SplitMix64.Unit(hash, 1)) * plan.Size * 0.6f;
            var x = plan.X + (int)(MathF.Cos(angle) * away);
            var z = plan.Z + (int)(MathF.Sin(angle) * away);
            // Smaller at every try, so an island with little room still gets a tarn
            var share = MathUtils.Lerp(SkyIslandBodyConfig.LakeMaxShare, SkyIslandBodyConfig.LakeMinShare,
                attempt / (SkyIslandBodyConfig.LakeTries * 0.7f));
            var radius = Math.Clamp(plan.Size * share, SkyIslandBodyConfig.LakeMinRadius, SkyIslandBodyConfig.LakeMaxRadius);
            if (TryLake(land, x, z, radius, hash) is { } lake) return lake;
        }

        return null;
    }

    private static SkyIslandBody? TryLake(SkyIslandBody land, int x, int z, float radius, ulong hash)
    {
        const float bank = 1f + SkyIslandBodyConfig.LakeBankShare;
        var reach = (int)MathF.Ceiling(radius * bank) + 1;
        var basin = new List<(int X, int Z, float Share, SkySpan Land)>();
        var tops = new List<int>();
        for (var dx = -reach; dx <= reach; dx++)
        for (var dz = -reach; dz <= reach; dz++)
        {
            // The outline bends in at the noise's word, never out
            var bend = 0.5f + 0.5f * SkyIslands.OutlineNoise.GetNoise(x + dx, z + dz);
            var share = MathF.Sqrt(dx * dx + dz * dz) / (radius * (1f - 0.35f * bend));
            if (share >= bank) continue;
            if (!land.TryTop(x + dx, z + dz, out var span)) return null;
            basin.Add((x + dx, z + dz, share, span));
            tops.Add(span.Top);
        }

        // Its surface at the lower ground of the spot, so the banks are cut down to it more than they are raised
        tops.Sort();
        var level = tops[tops.Count / 4];
        if (tops[0] < level - SkyIslandBodyConfig.LakeMaxDam) return null;
        var depth = MathUtils.Lerp(SkyIslandBodyConfig.LakeMinDepth, SkyIslandBodyConfig.LakeMaxDepth, SplitMix64.Unit(hash, 2));
        var changed = new Dictionary<(int, int), SkySpan>();
        foreach (var (cx, cz, share, span) in basin)
        {
            var wet = share < 1f;
            var top = wet
                ? level - 1 - (int)(depth * (1f - share * share))
                : Math.Max(level, (int)MathF.Round(MathUtils.Lerp(level + 0.4f, span.Top, MathUtils.SmoothStep(1f, bank, share))));
            if (span.Bottom > top - 2) return null;
            changed[(cx, cz)] = new SkySpan(span.Bottom, (short)top, (short)(wet ? level : top));
        }

        return Sealed(land.With(SkyIslandFeature.Lake, x, z, changed), changed);
    }

    // The body, unless some of its water has open air beside or under it: then it would spill, so the feature is refused
    private static SkyIslandBody? Sealed(SkyIslandBody body, Dictionary<(int X, int Z), SkySpan> changed)
    {
        foreach (var ((x, z), span) in changed)
        {
            if (span.Water == span.Top) continue;
            if (!Holds(body, x + 1, z, span) || !Holds(body, x - 1, z, span) || !Holds(body, x, z + 1, span) || !Holds(body, x, z - 1, span))
                return null;
        }

        return body;
    }

    private static bool Holds(SkyIslandBody body, int x, int z, in SkySpan water) =>
        body.TryTop(x, z, out var beside) && beside.Bottom <= water.Top + 1 && beside.Water >= water.Water;
}
