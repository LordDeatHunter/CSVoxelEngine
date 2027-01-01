using System;
using System.Collections.Generic;
using System.Numerics;

namespace VoxelEngine.WorldGen.Sky.Islands;

/// <summary>
/// Scoops a few shallow pockets out of an island's underside and low flanks before its columns become spans: a round scoop,
/// a slanted slot, a low wide overhang or a pair of nostrils, each ending in the rock a few blocks in. A place is taken only
/// where solid rock is left over, behind and beside the pocket, so none ever opens the land above, meets a hole or another
/// pocket, or cuts a piece off. What grows on any underside (<see cref="SkyFlora"/>) grows in them too. Pure.
/// </summary>
internal static class SkyIslandPockets
{
    private const ulong Salt = 0x504F434BUL; // "POCK"

    /// <summary>The reach of the ball the way into the rock is felt in.</summary>
    private const int Feel = 4;

    /// <summary>Carves the pockets of <paramref name="plan"/> out of its <paramref name="cells"/>, whose ground level is row
    /// <paramref name="ground"/>.</summary>
    internal static void Carve(SkyIslandPlan plan, SkyCellMask cells, int ground)
    {
        var rolls = new SplitMix64(SplitMix64.Mix(plan.Hash + Salt));
        if (rolls.NextFloat() >= SkyIslandBodyConfig.PocketChance[plan.Tier]) return;
        var wanted = 1 + rolls.NextInt(SkyIslandBodyConfig.PocketMost[plan.Tier]);
        var cut = new List<SkyPocket>(wanted);
        for (var attempt = 0; attempt < wanted * SkyIslandBodyConfig.PocketTries && cut.Count < wanted; attempt++)
        {
            var found = rolls.NextFloat() < 0.5f ? FindUnder(cells, rolls) : FindOnFlank(plan, cells, rolls, ground);
            if (found is not { } mouth || cut.Exists(p => IsNear(p, mouth)) || InwardAt(cells, mouth) is not { } inward) continue;
            foreach (var pocket in Shape(rolls, mouth, inward, Math.Clamp(plan.Size / 24f, 0.6f, 1.2f)))
                if (Fits(cells, pocket))
                {
                    Scoop(cells, pocket);
                    cut.Add(pocket);
                }
        }
    }

    private static bool IsNear(in SkyPocket pocket, Vector3 mouth) =>
        Vector3.Distance(pocket.Mouth, mouth) < pocket.HalfWide + 6f + SkyIslandBodyConfig.PocketSpace;

    // The underside of a column anywhere under the land
    private static Vector3? FindUnder(SkyCellMask cells, SplitMix64 rolls)
    {
        int x = rolls.NextInt(cells.Side), z = rolls.NextInt(cells.Side);
        var y = cells.LowestOf(x, z);
        return y < 0 ? null : new Vector3(x, y, z);
    }

    // The first rock on the way in from the open sky at some height under the ground level
    private static Vector3? FindOnFlank(SkyIslandPlan plan, SkyCellMask cells, SplitMix64 rolls, int ground)
    {
        var y = ground - 3 - rolls.NextInt(Math.Max(1, plan.Drop * 2 / 3));
        var angle = rolls.NextFloat() * MathF.Tau;
        var aside = (rolls.NextFloat() - 0.5f) * plan.Size;
        float dx = MathF.Cos(angle), dz = MathF.Sin(angle), middle = cells.Side * 0.5f;
        for (var i = middle; i > 0f; i--)
        {
            int x = (int)(middle + dx * i - dz * aside), z = (int)(middle + dz * i + dx * aside);
            if (cells.IsLand(x, y, z)) return new Vector3(x, y, z);
        }

        return null;
    }

    // The way into the rock at a cell of its surface, or null where that is down: on the land
    private static Vector3? InwardAt(SkyCellMask cells, Vector3 at)
    {
        var sum = Vector3.Zero;
        for (var x = -Feel; x <= Feel; x++)
        for (var y = -Feel; y <= Feel; y++)
        for (var z = -Feel; z <= Feel; z++)
            if (x * x + y * y + z * z <= Feel * Feel && cells.IsLand((int)at.X + x, (int)at.Y + y, (int)at.Z + z)) sum += new Vector3(x, y, z);
        if (sum.LengthSquared() < 1f) return null;
        sum = Vector3.Normalize(sum);
        return sum.Y < -0.15f ? null : sum;
    }

    // One pocket, or a pair of nostrils, of a kind that suits the slope
    private static SkyPocket[] Shape(SplitMix64 rolls, Vector3 mouth, Vector3 inward, float scale)
    {
        var kind = rolls.NextFloat();
        var bend = rolls.NextFloat() * MathF.Tau;
        if (inward.Y < 0.8f && kind < 0.45f)
        {
            // A low wide overhang, level in the flank
            var level = Vector3.Normalize(new Vector3(inward.X, MathF.Min(0.15f, inward.Y), inward.Z));
            return [Of(level, 0f, rolls.NextFloat(4.6f, 6f), rolls.NextFloat(2.3f, 3.1f), rolls.NextFloat(4.5f, 7.5f))];
        }

        // Slanted into the rock, never straight
        var lean = new Vector3(rolls.NextFloat(-1f, 1f), rolls.NextFloat(-0.3f, 0.3f), rolls.NextFloat(-1f, 1f)) * 0.45f;
        var way = Vector3.Normalize(inward + lean);
        if (kind < 0.65f) return [Of(way, bend, rolls.NextFloat(4.2f, 6f), rolls.NextFloat(1.9f, 2.7f), rolls.NextFloat(4f, 8f))];
        if (kind < 0.8f)
        {
            var nostril = Of(way, 0f, rolls.NextFloat(2.1f, 2.8f), rolls.NextFloat(2.3f, 3.3f), rolls.NextFloat(4f, 6.5f));
            var apart = nostril.Side * (nostril.HalfWide + 1.7f);
            return [nostril with { Mouth = mouth - apart }, nostril with { Mouth = mouth + apart, Depth = nostril.Depth * rolls.NextFloat(0.8f, 1f) }];
        }

        var round = rolls.NextFloat(2.8f, 5.4f);
        return [Of(way, bend, round, round * rolls.NextFloat(0.75f, 1f), rolls.NextFloat(3.5f, 7.5f))];

        // Its wide side level, then turned about the way in
        SkyPocket Of(Vector3 into, float turn, float wide, float tall, float depth)
        {
            var flat = Vector3.Cross(into, MathF.Abs(into.Y) > 0.95f ? Vector3.UnitX : Vector3.UnitY);
            flat = Vector3.Normalize(flat);
            var side = flat * MathF.Cos(turn) + Vector3.Cross(into, flat) * MathF.Sin(turn);
            return new SkyPocket(mouth, into, side, Math.Clamp(wide * scale, 2f, SkyIslandBodyConfig.PocketMaxHalf),
                MathF.Max(1.9f, tall * scale), Math.Clamp(depth * scale, 3f, SkyIslandBodyConfig.PocketMaxDepth), bend);
        }
    }

    // Whether the pocket is sunk into solid rock, with rock over, behind and beside it
    private static bool Fits(SkyCellMask cells, in SkyPocket pocket)
    {
        const float wall = SkyIslandBodyConfig.PocketWall;
        var reach = (int)MathF.Ceiling(pocket.Reach + wall);
        int mx = (int)pocket.Mouth.X, my = (int)pocket.Mouth.Y, mz = (int)pocket.Mouth.Z;
        // Near the mouth the surface may fall away; from a third of the way in it may not
        var walled = pocket.Depth * 0.35f;
        // Most places fail right behind the mouth, where the rock is too thin
        for (var deep = walled + 1f; deep < pocket.Depth + wall - 1f; deep++)
        {
            var at = pocket.Mouth + pocket.Inward * deep;
            if (!cells.IsLand((int)MathF.Round(at.X), (int)MathF.Round(at.Y), (int)MathF.Round(at.Z))) return false;
        }

        int inside = 0, rock = 0;
        for (var x = mx - reach; x <= mx + reach; x++)
        for (var z = mz - reach; z <= mz + reach; z++)
        {
            var highest = -1;
            for (var y = my - reach; y <= my + reach; y++)
            {
                var at = new Vector3(x, y, z);
                if (!pocket.Holds(at, wall)) continue;
                var land = cells.IsLand(x, y, z);
                var deep = pocket.DepthOf(at);
                if (deep > walled && !land) return false;
                if (!pocket.Holds(at)) continue;
                if (land) highest = y;
                if (deep < 0f) continue;
                inside++;
                if (land) rock++;
            }

            if (highest < 0) continue;
            for (var up = 1; up <= SkyIslandBodyConfig.PocketRoof; up++)
                if (!cells.IsLand(x, highest + up, z)) return false;
        }

        return rock >= 20 && rock * 4 >= inside * 3;
    }

    private static void Scoop(SkyCellMask cells, in SkyPocket pocket)
    {
        var reach = (int)MathF.Ceiling(pocket.Reach);
        int mx = (int)pocket.Mouth.X, my = (int)pocket.Mouth.Y, mz = (int)pocket.Mouth.Z;
        for (var x = mx - reach; x <= mx + reach; x++)
        for (var z = mz - reach; z <= mz + reach; z++)
        for (var y = my - reach; y <= my + reach; y++)
            if (cells.IsLand(x, y, z) && pocket.Holds(new Vector3(x, y, z))) cells.Clear(x, y, z);
    }
}
