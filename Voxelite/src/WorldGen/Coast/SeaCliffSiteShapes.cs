using System;

namespace VoxelEngine.WorldGen.Coast;

/// <summary>
/// The hollows of the sea cliff sites as pure per-cell functions: whether a site hollows a cell (water at or under sea
/// level, air above), lays rock into open water there (a shelf, a boulder) or leaves it. <paramref name="rough"/> in
/// the methods below is the carver's 3D wall roughness at the cell and <paramref name="bump"/> its 2D bump field at
/// the column, both -1..1, so the stamp and the point query (<see cref="SeaCliffCarver.CarvesAt"/>) answer alike.
/// Every opening keeps <see cref="SeaCliffConfig.RoofMin"/> of rock over it by its site's height cap.
/// </summary>
internal static class SeaCliffSiteShapes
{
    private const float Sea = WorldGenerationConfig.SeaLevel;

    /// <summary>The lowest and highest y any site touches (the stamp's band), for a site at sea level.</summary>
    internal const int LowestY = WorldGenerationConfig.SeaLevel - SeaCliffConfig.MaxCarveDepth;

    /// <summary>What <paramref name="site"/> does to cell (x, y, z).</summary>
    internal static SeaCliffCell Cell(in SeaCliffSite site, float x, int y, float z, float rough, float bump) => site.Kind switch
    {
        SeaCliffSiteKind.Arch => Arch(site, x, y, z, rough),
        SeaCliffSiteKind.SeaCave => SeaCave(site, x, y, z, rough),
        SeaCliffSiteKind.CarveIn => CarveIn(site, x, y, z, rough, bump),
        SeaCliffSiteKind.Through => Through(site, x, y, z, rough),
        _ => SeaCliffCell.Keep,
    };

    /// <summary>The highest y a site's hollow or rock reaches.</summary>
    internal static int HighestY(in SeaCliffSite site) => (int)MathF.Ceiling(Sea + site.Height * 1.3f) + 2;

    // The opening through the headland: a half ellipse over the water, straight down below it, across the whole finger
    private static SeaCliffCell Arch(in SeaCliffSite site, float x, int y, float z, float rough)
    {
        if (SeaCliffSites.HeadlandDistance(site, x, z) > 2f) return SeaCliffCell.Keep;
        var center = site.Length - SeaCliffConfig.ArchTipRock - site.Span;
        var du = (-site.Along(x, z) - center) / (site.Span * (1f + 0.15f * rough));
        if (y <= Sea) return MathF.Abs(du) <= 1f && y >= Sea - ArchWaterDepth ? SeaCliffCell.Hollow : SeaCliffCell.Keep;
        var dy = (y - Sea) / site.Height;
        return du * du + dy * dy <= 1f ? SeaCliffCell.Hollow : SeaCliffCell.Keep;
    }

    // Water under the arch stays deep enough to boat and swim through
    private const float ArchWaterDepth = 10f;

    // A low wide mouth, a passage bending once to one side, and a domed chamber at its end
    private static SeaCliffCell SeaCave(in SeaCliffSite site, float x, int y, float z, float rough)
    {
        var t = site.Along(x, z);
        if (t < -3f) return SeaCliffCell.Keep;
        var bend = SeaCliffConfig.CaveBend * site.Side * MathF.Sin(MathF.PI * Math.Clamp(t / site.Length, 0f, 1f));
        var a = site.Across(x, z) - bend;
        var wall = 1f + 0.2f * rough;
        var below = (Sea - y) / SeaCliffConfig.CaveWaterDepth;

        if (t <= site.Length)
        {
            var half = MathUtils.Lerp(SeaCliffConfig.CaveMouthHalfWidth, SeaCliffConfig.CavePassageHalfWidth,
                MathUtils.SmoothStep(0f, 6f, t));
            var height = MathUtils.Lerp(SeaCliffConfig.CaveMouthHeight, site.Height * 0.6f,
                MathUtils.SmoothStep(site.Length * 0.4f, site.Length, t));
            var q = a / half;
            var v = y >= Sea ? (y - Sea) / height : below;
            if (q * q + v * v <= wall) return SeaCliffCell.Hollow;
        }

        var dt = (t - site.Length) / site.Radius;
        var da = a / site.Radius;
        var dv = y >= Sea ? (y - Sea) / site.Height : below;
        return dt * dt + da * da + dv * dv <= wall ? SeaCliffCell.Hollow : SeaCliffCell.Keep;
    }

    // A wide bite under a roof that slopes down toward the back; the floor rises inside to shallow water over rock
    // shelves and boulders, one side wall keeps a dry ledge, and a shallow rock shelf runs out in front
    private static SeaCliffCell CarveIn(in SeaCliffSite site, float x, int y, float z, float rough, float bump)
    {
        var t = site.Along(x, z);
        var a = site.Across(x, z);
        var half = site.HalfWidth;
        var depth = site.Span;
        if (t < 0f)
        {
            // The shelf in front, sloping down away from the mouth
            if (t < -SeaCliffConfig.CarveInShelfReach || MathF.Abs(a) > half * (1f + 0.1f * rough)) return SeaCliffCell.Keep;
            var out01 = -t / SeaCliffConfig.CarveInShelfReach;
            var shelfTop = Sea - SeaCliffConfig.CarveInShelfDepth - MathF.Round(out01 * out01 * 5f - bump * 1.2f);
            if (y <= shelfTop) return SeaCliffCell.Rock;
            if (t > -2f) return CarveInHollow(site, t, a, y, rough, bump, half, depth);
            return SeaCliffCell.Keep;
        }
        return CarveInHollow(site, t, a, y, rough, bump, half, depth);
    }

    private static SeaCliffCell CarveInHollow(in SeaCliffSite site, float t, float a, int y, float rough, float bump,
        float half, float depth)
    {
        var tc = MathF.Max(t, 0f);
        var plan = (a / half) * (a / half) + (tc / depth) * (tc / depth);
        if (plan > 1f + 0.12f * rough) return SeaCliffCell.Keep;

        var across = MathF.Sqrt(MathF.Max(0f, 1f - (a / half) * (a / half)));
        var roof = Sea + MathUtils.Lerp(site.Height, SeaCliffConfig.CarveInBackHeight, tc / depth)
            * MathF.Pow(across, 0.4f) + rough;
        if (y > roof) return SeaCliffCell.Keep;

        // The floor: deep at the mouth, rising in steps to shallow rock shelves at the back, boulders breaking the water
        var floor = MathF.Round(MathUtils.Lerp(Sea - 5f, Sea - 1.5f, MathUtils.SmoothStep(0f, depth * 0.75f, tc)) + bump * 1.3f);
        if (bump > 0.55f) floor = Sea + (bump > 0.8f ? 1f : 0f);
        // The dry ledge along the chosen side wall
        var wallAt = half * MathF.Sqrt(MathF.Max(0f, 1f - (tc / depth) * (tc / depth)));
        if (a * site.Side > wallAt - SeaCliffConfig.CarveInLedgeWidth) floor = Sea + 1f;
        return y > floor ? SeaCliffCell.Hollow : SeaCliffCell.Keep;
    }

    // A flooded passage under an arched roof straight through to the clearing, and a pool at its inner end
    private static SeaCliffCell Through(in SeaCliffSite site, float x, int y, float z, float rough)
    {
        var t = site.Along(x, z);
        if (t < -3f) return SeaCliffCell.Keep;
        var a = site.Across(x, z);
        var wall = 1f + 0.18f * rough;
        if (t <= site.Length + 2f)
        {
            var q = a / SeaCliffConfig.ThroughHalfWidth;
            var v = y >= Sea ? (y - Sea) / site.Height : (Sea - y) / SeaCliffConfig.ThroughWaterDepth;
            if (q * q + v * v <= wall) return SeaCliffCell.Hollow;
        }

        if (y > Sea + 1 || y <= Sea - SeaCliffConfig.ThroughWaterDepth) return SeaCliffCell.Keep;
        var poolT = t - (site.Length + SeaCliffConfig.ClearingPoolRadius - 1f);
        var r = SeaCliffConfig.ClearingPoolRadius * (1f + 0.15f * rough);
        return poolT * poolT + a * a <= r * r ? SeaCliffCell.Hollow : SeaCliffCell.Keep;
    }
}
