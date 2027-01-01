using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Sky.Wonders.Platforms.Terrace;
using VoxelEngine.WorldGen.Sky.Islands;
using VoxelEngine.WorldGen.Structures;

namespace VoxelEngine.WorldGen.Sky.Wonders.Platforms;

/// <summary>
/// Finds the places the platforms of an island hang at (<see cref="SkyIslandFeature.Platform"/>), asking only its finished land:
/// a floor under rock at all four corners, near enough to it for the strands and clear of the belly, that a player can climb
/// down to, over the rim or through a shaft where the rock is thin. The designs are tried in the order the island rolls them, and
/// a small lookout last. Pure.
/// </summary>
internal sealed class HangingSiteSearch
{
    private const ulong Salt = 0x48504C46UL;

    // A rim is followed by this much level ground to walk up to it on, a shaft's head stands on this much round it
    private const int RimApproach = 3, ShaftGround = 2;

    // The steps from the rim to the rope that hangs from the jetty
    private const int JettyReach = 2;

    private readonly SkyIslandPlan _plan;
    private readonly SkyIslandBody _land;

    // The smaller decks a terrace has to have room for
    private int _wings;

    private HangingSiteSearch(SkyIslandPlan plan, SkyIslandBody land) => (_plan, _land) = (plan, land);

    /// <summary>The land with its platforms on it and their shafts cut, or null where none fits or a sky ruin stands.</summary>
    internal static SkyIslandBody? TryHang(SkyIslandPlan plan, SkyIslandBody land)
    {
        var island = SkyIsland.Of(plan);
        if (RuinPlacement.SkyRuinRolls(island, RuinPlacement.SkyHash(island))) return null;
        var search = new HangingSiteSearch(plan, land);
        var hash = SplitMix64.Mix(plan.Hash ^ Salt);
        if (plan.Rolled == SkyIslandFeature.Terrace)
            return search.FindTerrace(hash) is { } terrace ? land.Hung(plan.Rolled, [terrace], Shafts(terrace)) : null;
        if (search.Find(hash, null) is not { } first) return null;
        var sites = new List<HangingSite> { first };
        if (plan.Size >= HangingPlatformConfig.SecondMinReach && SplitMix64.Unit(hash, 0) < HangingPlatformConfig.SecondChance
                           && search.Find(SplitMix64.Mix(hash + 1), first) is { } second) sites.Add(second);
        return land.Hung(plan.Rolled, sites.ToArray(), Shafts(sites.ToArray()));
    }

    // One with a smaller deck on every side it can have one on, else the first with enough of them
    private HangingSite? FindTerrace(ulong hash)
    {
        for (_wings = TerraceRoom.MostWings; _wings >= HangingPlatformConfig.TerraceLeastWings; _wings--)
            if (Find(HangingStyle.WaystoneTerrace, hash, HangingPlatformConfig.TerraceTries, null) is { } site) return site;
        return null;
    }

    // The columns the ways go down through the rock in
    private static HashSet<(int X, int Z)> Shafts(params ReadOnlySpan<HangingSite> sites)
    {
        var shafts = new HashSet<(int X, int Z)>();
        foreach (var site in sites)
            if (!site.ByRim) shafts.Add(site.Column(site.WayU, site.WayV));
        return shafts;
    }

    private HangingSite? Find(ulong hash, HangingSite? beside)
    {
        const int styles = (int)HangingStyle.Lookout;
        var turn = (int)(SplitMix64.Unit(hash, 1) * styles);
        // Coprime to the count of designs, so no island tries one twice
        var stride = 1 + 2 * (int)(SplitMix64.Unit(hash, 2) * styles / 2);
        for (var i = 0; i < HangingPlatformConfig.StylesTried; i++)
        {
            var style = (HangingStyle)((turn + i * stride) % styles);
            // Never two of a kind under one island
            if (style == beside?.Style) continue;
            if (Find(style, hash + (ulong)(1000 * (i + 1)), HangingPlatformConfig.TriesPerStyle, beside) is { } site) return site;
        }

        return Find(HangingStyle.Lookout, hash + 9000, HangingPlatformConfig.LookoutTries, beside);
    }

    private HangingSite? Find(HangingStyle style, ulong hash, int tries, HangingSite? beside)
    {
        for (var attempt = 0; attempt < tries; attempt++)
        {
            var roll = SplitMix64.Mix(hash + (ulong)attempt);
            var measure = HangingMeasure.Of(style, roll);
            var site = SplitMix64.Unit(roll, 10) < HangingPlatformConfig.RimShare ? OverRim(style, measure, roll) : UnderShaft(style, measure, roll);
            if (site != null && (beside == null || !site.Crowds(beside))) return site;
        }

        return null;
    }

    // Down a rope from a jetty over the rim, to a landing before the floor's edge
    private HangingSite? OverRim(HangingStyle style, HangingMeasure measure, ulong roll)
    {
        var turn = Math.Min(3, (int)(SplitMix64.Unit(roll, 11) * 4f));
        var lane = (int)((SplitMix64.Unit(roll, 12) * 2f - 1f) * 0.7f * _plan.Size);
        // The lane is walked in from the open sky on the platform's own axes
        var axes = new HangingSite(roll, style, _plan.X, 0, _plan.Z, turn, measure, 0, 0, true);
        for (var u = _plan.Radius; u > 6; u--)
        {
            var (x, z) = axes.Column(u, lane);
            if (!_land.TryTop(x, z, out var rim)) continue;
            if (!IsLevelApproach(axes, u, lane, rim.Top)) return null;
            var inset = 1 + (int)(SplitMix64.Unit(roll, 13) * 3f);
            var wayU = measure.HalfU + inset + JettyReach;
            var (midX, midZ) = axes.Column(u + JettyReach - wayU, lane - measure.WayV);
            return Settle(axes with { X = midX, Z = midZ, WayU = wayU, WayTop = rim.Top });
        }

        return null;
    }

    // Dry ground with steps of at most a block, from the rim inward
    private bool IsLevelApproach(HangingSite axes, int u, int lane, int top)
    {
        for (var back = 0; back <= RimApproach; back++)
        {
            var (x, z) = axes.Column(u - back, lane);
            if (!_land.TryTop(x, z, out var span) || span.Water > span.Top || Math.Abs(span.Top - top) > 1) return false;
            top = span.Top;
        }

        return true;
    }

    // Down a rope through a shaft of one column, straight onto the floor
    private HangingSite? UnderShaft(HangingStyle style, HangingMeasure measure, ulong roll)
    {
        var angle = SplitMix64.Unit(roll, 12) * MathF.Tau;
        var away = MathF.Sqrt(SplitMix64.Unit(roll, 13)) * 0.85f * _plan.Size;
        int x = _plan.X + (int)(MathF.Cos(angle) * away), z = _plan.Z + (int)(MathF.Sin(angle) * away);
        if (!_land.TryTop(x, z, out var head) || head.Top - _land.At(x, z)[0].Bottom > HangingPlatformConfig.ShaftMost) return null;
        for (var dx = -ShaftGround; dx <= ShaftGround; dx++)
        for (var dz = -ShaftGround; dz <= ShaftGround; dz++)
            if (!_land.TryTop(x + dx, z + dz, out var span) || span.Water > span.Top || Math.Abs(span.Top - head.Top) > 1) return null;

        var wayU = measure.HalfU - 1;
        var axes = new HangingSite(roll, style, x, 0, z, Math.Min(3, (int)(SplitMix64.Unit(roll, 11) * 4f)), measure, wayU, head.Top, false);
        var (midX, midZ) = axes.Column(-wayU, -measure.WayV);
        return Settle(axes with { X = midX, Z = midZ });
    }

    // The floor's row under the lowest rock over it, if the strands reach and nothing of the land is in the way
    private HangingSite? Settle(HangingSite site)
    {
        if (site.Style == HangingStyle.WaystoneTerrace)
            return new TerraceRoom(_plan, _land).Settle(site, _wings) is { } terrace && (!terrace.ByRim || IsWayOpen(terrace)) ? terrace : null;
        int halfU = site.HalfU, halfV = site.HalfV;
        // The corners first: most places that fail do so there
        var highest = int.MinValue;
        foreach (var (u, v) in ((int, int)[])[(-halfU, -halfV), (-halfU, halfV), (halfU, -halfV), (halfU, halfV)])
        {
            if (Hull(site, u, v) is not { } rock) return null;
            highest = Math.Max(highest, rock);
        }

        var lowest = int.MaxValue;
        for (var u = -halfU - 1; u <= halfU + 1; u++)
        for (var v = -halfV - 1; v <= halfV + 1; v++)
            if (Hull(site, u, v) is { } rock) lowest = Math.Min(lowest, rock);

        var y = lowest - 1 - site.Measure.Clear;
        if (highest - 1 - y > HangingPlatformConfig.MaxStrand || site.WayTop - y > HangingPlatformConfig.MaxClimb) return null;
        if (y - HangingSite.Under < HangingGrove.LowestRow(_plan)) return null;
        site = site with { Y = y };
        return IsInside(site) && (!site.ByRim || IsWayOpen(site)) ? site : null;
    }

    // No part may leave the bounds the queries look for the island in
    private bool IsInside(HangingSite site)
    {
        foreach (var (u, v) in ((int, int)[])[(site.ReachU + 2, site.WayV - 2), (site.ReachU + 2, site.WayV + 2), (-site.HalfU - 1, -site.HalfV - 1),
                     (-site.HalfU - 1, site.HalfV + 1), (site.HalfU + 1, -site.HalfV - 1), (site.HalfU + 1, site.HalfV + 1)])
        {
            var (x, z) = site.Column(u, v);
            if (Math.Abs(x - _plan.X) > _plan.Radius || Math.Abs(z - _plan.Z) > _plan.Radius) return false;
        }

        return true;
    }

    // Headroom over the landing, and open sky round the rope from it up to the jetty
    private bool IsWayOpen(HangingSite site)
    {
        for (var u = site.HalfU + 1; u <= site.WayU + 1; u++)
        for (var v = site.WayV - 1; v <= site.WayV + 1; v++)
        {
            var hull = Hull(site, u, v);
            if (u >= site.WayU ? hull != null : hull <= site.Y + HangingPlatformConfig.MinClear) return false;
        }

        return true;
    }

    private int? Hull(HangingSite site, int u, int v)
    {
        var (x, z) = site.Column(u, v);
        var spans = _land.At(x, z);
        return spans.IsEmpty ? null : spans[0].Bottom;
    }
}
