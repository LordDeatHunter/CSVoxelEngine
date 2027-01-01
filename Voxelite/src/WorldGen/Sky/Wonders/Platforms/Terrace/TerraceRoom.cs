using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Sky.Islands;

namespace VoxelEngine.WorldGen.Sky.Wonders.Platforms.Terrace;

/// <summary>
/// Whether a waystone terrace fits at a place <see cref="HangingSiteSearch"/> tries, and on which row: rock over every post, near enough
/// for its strand, room for the shrine's roof, and room for smaller
/// decks round it, each turned, sized and set higher or lower as the rock over it allows. Asks only the island's finished land. Pure.
/// </summary>
internal sealed class TerraceRoom(SkyIslandPlan plan, SkyIslandBody land)
{
    private const int Kinds = 4;

    /// <summary>The most smaller decks a terrace has: one on every side but the way's.</summary>
    internal const int MostWings = 3;

    /// <summary>The site with its row and its smaller decks, or null where it does not fit or has fewer than
    /// <paramref name="leastWings"/> of them.</summary>
    internal HangingSite? Settle(HangingSite site, int leastWings)
    {
        // The posts first: most places that fail do so there
        var highest = int.MinValue;
        foreach (var (u, v) in TerraceDeck.Posts(site))
        {
            if (Hull(site, u, v) is not { } rock) return null;
            highest = Math.Max(highest, rock);
        }

        int overDeck = int.MaxValue, overShrine = int.MaxValue;
        for (var u = -site.HalfU - 1; u <= site.HalfU + TerraceDeck.Balcony + 1; u++)
        for (var v = -site.HalfV - 1; v <= site.HalfV + 1; v++)
        {
            if (Hull(site, u, v) is not { } rock) continue;
            overDeck = Math.Min(overDeck, rock);
            if (TerraceShrine.IsUnderRoof(u, v)) overShrine = Math.Min(overShrine, rock);
        }

        var y = Math.Min(overDeck - 1 - TerraceDeck.Rows, overShrine - 1 - TerraceShrine.Rows);
        // Both halves of the waystone in one chunk
        if (((y + TerraceShrine.StoneRow) & (Chunk.Size - 1)) == Chunk.Size - 1) y--;
        if (highest - 1 - y > HangingPlatformConfig.TerraceMaxStrand || site.WayTop - y > HangingPlatformConfig.TerraceMaxClimb) return null;
        if (y - HangingSite.Under < HangingGrove.LowestRow(plan)) return null;
        site = site with { Y = y };
        var wings = FindWings(site);
        if (wings.Count < leastWings) return null;
        site = site with { Wings = wings.ToArray() };
        return IsInside(site) ? site : null;
    }

    // One deck on each side but the way's, where it fits, the kinds in the order this terrace rolls
    private List<TerraceWing> FindWings(HangingSite site)
    {
        var wings = new List<TerraceWing>();
        var turn = (int)(SplitMix64.Unit(site.Hash, 41) * Kinds);
        var stride = SplitMix64.Unit(site.Hash, 42) < 0.5f ? 1 : Kinds - 1;
        foreach (var (outU, outV) in ((int, int)[])[(0, 1), (0, -1), (-1, 0)])
        {
            for (var i = 0; i < Kinds; i++)
            {
                var kind = (TerraceWingKind)((turn + i * stride) % Kinds);
                if (wings.Exists(w => w.Kind == kind) || Find(site, kind, outU, outV) is not { } wing) continue;
                wings.Add(wing);
                break;
            }

            turn += stride;
        }

        return wings;
    }

    private TerraceWing? Find(HangingSite site, TerraceWingKind kind, int outU, int outV)
    {
        var hash = SplitMix64.Mix(site.Hash + (ulong)(10 * (int)kind + 3 * outU + outV + 100));
        var edge = outU != 0 ? site.HalfU : site.HalfV;
        for (var attempt = 0; attempt < HangingPlatformConfig.TerraceWingTries; attempt++)
        {
            var step = Pick(attempt, 0, 3);
            // How far a wide deck lies to one side of its link
            var aside = -2 - Pick(attempt, 1, 3);
            var wing = kind switch
            {
                TerraceWingKind.Tea => new TerraceWing(kind, outU, outV, edge, -3 - step, 3 + step, 6, aside, aside + 6),
                TerraceWingKind.Lookout => new TerraceWing(kind, outU, outV, edge, 2 + step, 2 + step, 5, -2, 2),
                TerraceWingKind.Garden => new TerraceWing(kind, outU, outV, edge, 0, 4 + step, 6, aside, aside + 6),
                _ => new TerraceWing(kind, outU, outV, edge, -3 - step, 3 + step, 5, Math.Max(aside, -3), Math.Max(aside, -3) + 5),
            };
            if (Fits(site, wing)) return wing;
        }

        return null;

        int Pick(int attempt, int salt, int of) => (int)(SplitMix64.Unit(hash, 2 * attempt + salt) * of);
    }

    private bool Fits(HangingSite site, TerraceWing wing)
    {
        foreach (var a in (int[])[wing.First, wing.Last])
        foreach (var b in (int[])[wing.From, wing.To])
        {
            var (u, v) = wing.At(a, b);
            if (Hull(site, u, v) is not { } rock || rock - site.Y - wing.Row > HangingPlatformConfig.TerraceMaxStrand) return false;
        }

        for (var a = 1; a <= wing.Last + 1; a++)
        for (var b = wing.From - 1; b <= wing.To + 1; b++)
        {
            var (u, v) = wing.At(a, b);
            // Its stair still climbs from the main deck there
            var row = a <= wing.Link ? Math.Max(0, wing.Row) : wing.Row;
            if (Hull(site, u, v) <= site.Y + row + TerraceWing.Rows) return false;
        }

        return true;
    }

    // No part may leave the bounds the queries look for the island in
    private bool IsInside(HangingSite site)
    {
        var (minU, maxU, minV, maxV) = site.Bounds();
        foreach (var (u, v) in ((int, int)[])[(minU, minV), (minU, maxV), (maxU, minV), (maxU, maxV)])
        {
            var (x, z) = site.Column(u, v);
            if (Math.Abs(x - plan.X) > plan.Radius || Math.Abs(z - plan.Z) > plan.Radius) return false;
        }

        return true;
    }

    private int? Hull(HangingSite site, int u, int v)
    {
        var (x, z) = site.Column(u, v);
        var spans = land.At(x, z);
        return spans.IsEmpty ? null : spans[0].Bottom;
    }
}
