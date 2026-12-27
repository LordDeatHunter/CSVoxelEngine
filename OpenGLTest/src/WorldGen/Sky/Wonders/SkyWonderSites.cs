using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Sky.Islands;

namespace VoxelEngine.WorldGen.Sky.Wonders;

/// <summary>
/// Finds the strange islands (<c>/locate</c>): the nearest one to a point that carries a feature, and the spot on it a visitor
/// is put down at. Distances are counted in height too, since the sky is many storeys deep. A pure function of the seed;
/// builds the land of the islands it considers, nearest first.
/// </summary>
internal static class SkyWonderSites
{
    /// <summary>The nearest island with <paramref name="feature"/> within <paramref name="reach"/> blocks in plan that
    /// <paramref name="skip"/> does not pass over, or null (every world but a Dynamic one).</summary>
    internal static SkyIslandPlan? TryFindNearest(SkyIslandFeature feature, int x, int y, int z, int reach, Func<SkyIslandPlan, bool>? skip = null)
    {
        if (!SkyBiomes.OnSkyGround) return null;
        var found = new List<(double Distance, SkyIslandPlan Plan)>();
        for (var tier = 0; tier < SkyIslandBodyConfig.Tiers - 1; tier++)
        {
            var side = SkyIslandBodyConfig.CellBlocks[tier];
            for (var cx = (int)Math.Floor((x - reach) / (double)side); cx <= (x + reach) / (double)side; cx++)
            for (var cz = (int)Math.Floor((z - reach) / (double)side); cz <= (z + reach) / (double)side; cz++)
            for (var cy = 0; cy < SkyIslandSites.Rows(tier); cy++)
                if (SkyIslandSites.At(cx, cy, cz, tier) is { } plan && plan.Rolled == feature)
                    found.Add((SquareTo(plan, x, y, z), plan));
        }

        found.Sort(static (a, b) => a.Distance != b.Distance ? a.Distance.CompareTo(b.Distance) : a.Plan.Hash.CompareTo(b.Plan.Hash));
        foreach (var (_, plan) in found)
            if (plan.Body.Feature == feature && skip?.Invoke(plan) != true && LandingOn(plan) != null) return plan;
        return null;
    }

    /// <summary>The cell a visitor's feet are put in: in the mouth of a hollow, on the first ledge under a grove, on the bank
    /// where the water leaves the land. Null where the island carries none of them.</summary>
    internal static (int X, int Y, int Z)? LandingOn(SkyIslandPlan plan)
    {
        var body = plan.Body;
        if (body.Room is { } room) return (room.Mouth.X, room.FloorAt(room.Mouth.X, room.Mouth.Z) is var floor && floor != SkyRoom.None ? floor + 1 : room.Mouth.Y, room.Mouth.Z);
        if (body.Spill is { } spill)
        {
            var half = spill.Lanes.Length / 2;
            var lip = spill.Lanes[half];
            // Back from the rim and beside the stream
            for (var back = 2; back < 8; back++)
            {
                int x = lip.X - spill.Out.X * back + spill.Across.X * (half + 2), z = lip.Z - spill.Out.Z * back + spill.Across.Z * (half + 2);
                if (body.TryTop(x, z, out var span) && span.Water <= span.Top) return (x, span.Top + 1, z);
            }
        }

        return SkyGrowths.Of(plan).Landing;
    }

    private static double SquareTo(SkyIslandPlan plan, int x, int y, int z)
    {
        double dx = plan.X - x, dy = plan.Y - y, dz = plan.Z - z;
        return dx * dx + dy * dy + dz * dz;
    }
}
