using System;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Sky.Islands;

namespace VoxelEngine.WorldGen.Sky;

/// <summary>
/// The sky's great landmasses: floating continents hundreds to a thousand blocks across, beside the
/// ordinary islands. A landmass is one hashed candidate per <see cref="SkyIslandConfig.LandmassCellBlocks"/>
/// cell (<see cref="TerrainSites"/>), its size skewed toward the smaller ones, kept
/// <see cref="SkyIslandConfig.LandmassGapBlocks"/> clear of every lower-hash neighbor. It is a
/// <see cref="SkyIsland"/> with an <see cref="SkyIsland.Aspect"/>, so everything that reads islands (the stamp,
/// the flora, the sky trees, the ruins, the mob spawner) reads it unchanged.
///
/// Its outline is a long ellipse of a hashed turn and aspect whose point is first domain-warped by a coherent
/// noise, so the coast bends, bulges and cuts bays rather than tracing a disc, then roughened a few blocks
/// inward at the rim. Inside the coast it is shattered into plates (<see cref="SkyPlates"/>), each at its own
/// height with its own hills, plateau or peak and its own keel, an open rift along its border, and some
/// missing altogether; a column's top and underside ramp from the nearer of the coast and the rift, so every
/// plate is a floating island of its own, with the islands' stalactites. Pure functions of position and the
/// seed, like the islands: the point query equals the stamp bit for bit across seams. An ordinary island over
/// a landmass's plates hangs clear over or under them (<see cref="TryFindPlates"/>); in the bays, the holes and
/// the open sky of the bounding disc it drifts at any height.
///
/// The landmasses come in two sets (<see cref="SkyStoreys"/>): the first band's, one per cell, and the high ones over
/// it, rolled by a share of the same cells with a salt of their own, their base anywhere in the upper storeys but
/// skewed low, so the big land grows rarer the higher one climbs. The two never meet (the first band's stay under its
/// top, the high ones over it); the islands of a storey keep clear of and gather round the set of their storey only.
/// </summary>
internal static class SkyLandmasses
{
    private const int LandmassSalt = 0x534B594C; // "SKYL"
    private const int HighLandmassSalt = 0x534B5948; // "SKYH"

    /// <summary>How far a high landmass's hill and keel noises are sampled from the first band's, so one hanging over
    /// another does not repeat its hills.</summary>
    private const float HighNoiseOffset = 7919f;

    /// <summary>The warp noise channels, hills and keel; built by <see cref="Reseed"/>.</summary>
    private static FastNoiseLite _warpX, _warpZ, _hillNoise, _keelNoise;

    static SkyLandmasses() => Reseed();

    /// <summary>Builds the noises from the current seed (static constructor and <see cref="WorldSeed.Apply"/>).</summary>
    internal static void Reseed()
    {
        _warpX = TerrainGenerator.MakeNoise(175, 1f / 600f);
        _warpZ = TerrainGenerator.MakeNoise(176, 1f / 600f);
        _hillNoise = TerrainGenerator.MakeNoise(177, SkyIslandConfig.LandmassHillFrequency, octaves: 3);
        _keelNoise = TerrainGenerator.MakeNoise(178, SkyIslandConfig.LandmassKeelFrequency);
        SkyPlates.Reseed();
        SkyPlateLand.Reseed();
    }

    /// <summary>The landmass of cell (<paramref name="gx"/>, <paramref name="gz"/>) in <paramref name="set"/>
    /// (<see cref="SkyStoreys.FirstLandmasses"/> or <see cref="SkyStoreys.HighLandmasses"/>): false when the cell rolls
    /// none or gives way to a crowding neighbor of its set. The base height is rolled so its whole body stays in the set's
    /// band; a high landmass's <see cref="SkyIsland.Storey"/> is the upper storey its base lies in.</summary>
    internal static bool TryGetLandmass(int gx, int gz, out SkyIsland landmass, int set = SkyStoreys.FirstLandmasses)
    {
        landmass = default;
        var high = set == SkyStoreys.HighLandmasses;
        var salt = high ? HighLandmassSalt : LandmassSalt;
        var chance = high ? SkyIslandConfig.HighLandmassChance
            : SkyIslands.Organic ? SkyIslandConfig.DynamicLandmassChance : SkyIslandConfig.LandmassChance;
        if (!TerrainSites.TryRoll(gx, gz, SkyIslandConfig.LandmassCellBlocks, salt, chance,
                SkyIslandConfig.LandmassSizeSkew, out var hash, out var centerX, out var centerZ, out var size))
            return false;

        var radius = MathUtils.Lerp(SkyIslandConfig.LandmassMinRadius, SkyIslandConfig.LandmassMaxRadius, size);
        if (TerrainSites.YieldsToSizedNeighbor(gx, gz, hash, centerX, centerZ, radius,
                SkyIslandConfig.LandmassMinRadius, SkyIslandConfig.LandmassMaxRadius, SkyIslandConfig.LandmassGapBlocks,
                SkyIslandConfig.LandmassCellBlocks, salt, chance, SkyIslandConfig.LandmassSizeSkew))
            return false;

        var aspect = MathUtils.Lerp(SkyIslandConfig.LandmassMinAspect, 1f, SplitMix64.Unit(hash, 4));
        var angle = SplitMix64.Unit(hash, 5) * MathF.Tau;
        var hills = MathUtils.Lerp(SkyIslandConfig.LandmassMinHills, SkyIslandConfig.LandmassMaxHills, SplitMix64.Unit(hash, 6));
        var depth = MathUtils.Lerp(SkyIslandConfig.LandmassMinDepth, SkyIslandConfig.LandmassMaxDepth, SplitMix64.Unit(hash, 7));

        var plateBlocks = MathUtils.Lerp(SkyIslandConfig.PlateMinBlocks, SkyIslandConfig.PlateMaxBlocks, SplitMix64.Unit(hash, 9));

        // Where even its deepest and its tallest plate fit unmoved, so every plate has a height inside the band; a high
        // landmass's roll skewed toward the band's bottom
        var baseMin = SkyStoreys.LandmassBottom(set) + SkyPlates.MaxDown(depth);
        var baseMax = SkyStoreys.LandmassTop(set) - SkyIslandConfig.IslandFloraHeadroom - SkyPlates.MaxRise(hills);
        var heightRoll = SplitMix64.Unit(hash, 8);
        if (high) heightRoll = MathF.Pow(heightRoll, SkyIslandConfig.HighLandmassHeightSkew);
        var baseY = baseMin + (int)(heightRoll * (baseMax - baseMin + 1));
        landmass = new SkyIsland(centerX, centerZ, radius, baseY, hills, depth, aspect, angle, plateBlocks,
            Storey: high ? Math.Max(1, SkyStoreys.OfHeight(baseY)) : 0);
        return true;
    }

    /// <summary>The landmass set <paramref name="landmass"/> belongs to.</summary>
    internal static int SetOf(in SkyIsland landmass) =>
        landmass.Storey == 0 ? SkyStoreys.FirstLandmasses : SkyStoreys.HighLandmasses;

    /// <summary>The lowest and the highest cell any of <paramref name="landmass"/>'s plates, vines and flora can reach:
    /// every plate's base lies within <see cref="SkyIslandConfig.PlateHeightSpread"/> of the landmass's. A garden on it
    /// widens both by its own plate, hill and tree.</summary>
    internal static void Reach(in SkyIsland landmass, out int low, out int high)
    {
        var spread = (int)MathF.Ceiling(SkyIslandConfig.PlateHeightSpread) + 1;
        low = landmass.BaseY - spread - SkyPlates.MaxDown(landmass.Depth);
        high = landmass.BaseY + spread + SkyPlates.MaxRise(landmass.Dome) + SkyIslandConfig.IslandFloraHeadroom;
        if (!GardenPlacement.TryOnLandmass(landmass, out var garden)) return;
        low = Math.Min(low, garden.BottomY);
        high = Math.Max(high, garden.TopY);
    }

    /// <summary>Writes into <paramref name="into"/> from <paramref name="start"/> on every landmass of
    /// <paramref name="set"/> whose bounding disc can reach the box (inclusive world columns) and returns the new count.</summary>
    internal static int Collect(int minX, int minZ, int maxX, int maxZ, Span<SkyIsland> into, int start,
        int set = SkyStoreys.FirstLandmasses)
    {
        var reach = SkyIslandConfig.LandmassMaxRadius;
        TerrainSites.CellRange(minX, SkyIslandConfig.LandmassCellBlocks, reach, out var cellMinX, out _);
        TerrainSites.CellRange(maxX, SkyIslandConfig.LandmassCellBlocks, reach, out _, out var cellMaxX);
        TerrainSites.CellRange(minZ, SkyIslandConfig.LandmassCellBlocks, reach, out var cellMinZ, out _);
        TerrainSites.CellRange(maxZ, SkyIslandConfig.LandmassCellBlocks, reach, out _, out var cellMaxZ);

        var count = start;
        for (var gx = cellMinX; gx <= cellMaxX; gx++)
        for (var gz = cellMinZ; gz <= cellMaxZ; gz++)
        {
            if (!TryGetLandmass(gx, gz, out var landmass, set)) continue;
            if (landmass.CenterX + landmass.Radius < minX || landmass.CenterX - landmass.Radius > maxX + 1
                || landmass.CenterZ + landmass.Radius < minZ || landmass.CenterZ - landmass.Radius > maxZ + 1)
                continue;
            if (count == into.Length)
                throw new InvalidOperationException($"more than {into.Length} sky islands reach one box");

            into[count++] = landmass;
        }

        return count;
    }

    /// <summary>The width of the ring of broken-off islands around <paramref name="landmass"/>.</summary>
    internal static float FringeOf(in SkyIsland landmass) =>
        MathF.Min(landmass.Radius * SkyIslandConfig.LandmassFringeShare, SkyIslandConfig.LandmassFringeMaxBlocks);

    /// <summary>
    /// The first band's landmass whose bounding disc or fringe holds (x, z), with its 0..1 weight there: 1 inside the
    /// bounding disc, easing to 0 across the fringe. False in open sky clear of every landmass.
    /// </summary>
    internal static bool TryFindInfluence(float x, float z, out SkyIsland landmass, out float weight) =>
        TryFindInfluence(x, z, 0, out landmass, out weight);

    /// <summary>
    /// <see cref="TryFindInfluence(float, float, out SkyIsland, out float)"/> for the islands of <paramref name="storey"/>:
    /// the first band's landmasses for the first band, for an upper storey the high landmasses whose base lies in its band
    /// or within <see cref="SkyIslandConfig.HighLandmassStoreySlack"/> of it, so a storey's crumbs and denser islands
    /// gather round the land at its own heights.
    /// </summary>
    internal static bool TryFindInfluence(float x, float z, int storey, out SkyIsland landmass, out float weight)
    {
        var set = SkyStoreys.LandmassSetOf(storey);
        var reach = SkyIslandConfig.LandmassMaxRadius + SkyIslandConfig.LandmassFringeMaxBlocks;
        TerrainSites.CellRange(x, SkyIslandConfig.LandmassCellBlocks, reach, out var minX, out var maxX);
        TerrainSites.CellRange(z, SkyIslandConfig.LandmassCellBlocks, reach, out var minZ, out var maxZ);
        for (var gx = minX; gx <= maxX; gx++)
        for (var gz = minZ; gz <= maxZ; gz++)
        {
            if (!TryGetLandmass(gx, gz, out landmass, set)) continue;
            if (storey > 0 && (landmass.BaseY < SkyStoreys.Bottom(storey) - SkyIslandConfig.HighLandmassStoreySlack
                               || landmass.BaseY > SkyStoreys.Top(storey) + SkyIslandConfig.HighLandmassStoreySlack))
                continue;
            var dx = x - landmass.CenterX;
            var dz = z - landmass.CenterZ;
            var d = MathF.Sqrt(dx * dx + dz * dz);
            var fringe = FringeOf(landmass);
            if (d >= landmass.Radius + fringe) continue;
            weight = 1f - MathUtils.SmoothStep(landmass.Radius, landmass.Radius + fringe, d);
            return true;
        }

        landmass = default;
        weight = 0f;
        return false;
    }

    /// <summary>
    /// The plates of any of the first band's landmasses under a disc of <paramref name="radius"/> at (x, z), as the lowest
    /// cell any of them can reach and the highest (<see cref="SkyPlate.Floor"/>, <see cref="SkyPlate.Ceiling"/>): false over
    /// open sky, a bay or a missing plate, where a Legacy world's island may drift at any height. A conservative
    /// closed-form reject (<see cref="MayReach"/>) first, then the disc sampled on a grid of
    /// <see cref="SkyIslandConfig.LandmassClearanceSampleBlocks"/>. A plate counts wherever it lies inside the
    /// coast, rift or not, so an island in a rift hangs clear over or under both its sides.
    /// </summary>
    internal static bool TryFindPlates(float x, float z, float radius, out int floor, out int ceiling)
    {
        floor = int.MaxValue;
        ceiling = int.MinValue;
        var reach = SkyIslandConfig.LandmassMaxRadius + radius;
        TerrainSites.CellRange(x, SkyIslandConfig.LandmassCellBlocks, reach, out var minX, out var maxX);
        TerrainSites.CellRange(z, SkyIslandConfig.LandmassCellBlocks, reach, out var minZ, out var maxZ);
        for (var gx = minX; gx <= maxX; gx++)
        for (var gz = minZ; gz <= maxZ; gz++)
        {
            if (!TryGetLandmass(gx, gz, out var landmass)) continue;
            // Every land column lies inside the bounding disc (TryGetCoastEdge culls at it)
            var dx = x - landmass.CenterX;
            var dz = z - landmass.CenterZ;
            var spacing = landmass.Radius + radius;
            if (dx * dx + dz * dz >= spacing * spacing) continue;
            if (MayReach(landmass, dx, dz, radius)) SamplePlates(landmass, x, z, radius, ref floor, ref ceiling);
        }

        return floor <= ceiling;
    }

    /// <summary>Widens <paramref name="floor"/>..<paramref name="ceiling"/> by every plate of
    /// <paramref name="landmass"/> a grid over the disc finds inside the coast.</summary>
    private static void SamplePlates(in SkyIsland landmass, float x, float z, float radius, ref int floor, ref int ceiling)
    {
        const int Step = SkyIslandConfig.LandmassClearanceSampleBlocks;
        var steps = (int)MathF.Ceiling(radius / Step);
        var limit = (radius + Step * 0.5f) * (radius + Step * 0.5f);
        for (var i = -steps; i <= steps; i++)
        for (var j = -steps; j <= steps; j++)
        {
            if ((i * i + j * j) * (float)(Step * Step) > limit) continue;
            var px = (int)MathF.Floor(x) + i * Step;
            var pz = (int)MathF.Floor(z) + j * Step;
            if (!TryGetCoastEdge(landmass, px, pz, out _, out _)) continue;

            var plate = SkyPlates.At(landmass, px, pz);
            if (plate.Missing) continue;
            floor = Math.Min(floor, plate.Floor);
            ceiling = Math.Max(ceiling, plate.Ceiling);
        }
    }

    /// <summary>
    /// Whether <paramref name="plan"/> stands closer than its <see cref="SkyIslandPlan.Space"/> to the land of any landmass
    /// of either set, a garden on it counted whole: its drums are measured against the landmass's own columns, sampled on
    /// a grid of <see cref="SkyIslandBodyConfig.LandSampleBlocks"/>, so an island may lie in a bay, over a rift or under a
    /// thin coast wherever the air round it is open.
    /// </summary>
    internal static bool Crowds(SkyIslandPlan plan)
    {
        var reach = SkyIslandConfig.LandmassMaxRadius + plan.Radius + plan.Space;
        TerrainSites.CellRange(plan.X, SkyIslandConfig.LandmassCellBlocks, reach, out var minX, out var maxX);
        TerrainSites.CellRange(plan.Z, SkyIslandConfig.LandmassCellBlocks, reach, out var minZ, out var maxZ);
        for (var set = SkyStoreys.FirstLandmasses; set <= SkyStoreys.HighLandmasses; set++)
        for (var gx = minX; gx <= maxX; gx++)
        for (var gz = minZ; gz <= maxZ; gz++)
        {
            if (!TryGetLandmass(gx, gz, out var landmass, set)) continue;
            Reach(landmass, out var low, out var high);
            if (plan.Y + plan.Rise + plan.Space < low || plan.Y - plan.Drop - plan.Space > high) continue;
            if (!MayReach(landmass, plan.X - landmass.CenterX, plan.Z - landmass.CenterZ, plan.Radius + plan.Space)) continue;
            if (GardenPlacement.TryOnLandmass(landmass, out var garden)
                && GardenShape.IsUnder(garden, plan.X, plan.Z, plan.Radius + plan.Space)
                && plan.Y - plan.Drop - plan.Space <= garden.TopY && plan.Y + plan.Rise + plan.Space >= garden.BottomY)
                return true;
            foreach (var disc in plan.Discs)
                if (Crowds(landmass, plan, disc)) return true;
        }

        return false;
    }

    // Whether one of the plan's drums stands too close to the landmass's columns
    private static bool Crowds(in SkyIsland landmass, SkyIslandPlan plan, in SkyDisc disc)
    {
        const int step = SkyIslandBodyConfig.LandSampleBlocks;
        var steps = (int)((disc.Radius + plan.Space) / step);
        for (var i = -steps; i <= steps; i++)
        for (var j = -steps; j <= steps; j++)
        {
            var across = MathF.Max(0f, step * MathF.Sqrt(i * i + j * j) - disc.Radius);
            if (across >= plan.Space) continue;
            var x = plan.X + (int)MathF.Floor(disc.X) + i * step;
            var z = plan.Z + (int)MathF.Floor(disc.Z) + j * step;
            if (!TryGetNaturalColumn(landmass, x, z, out _, out var bottom, out var top)) continue;
            var over = MathF.Max(0f, MathF.Max(plan.Y + disc.Low - top, bottom - plan.Y - disc.High) - SkyIslandBodyConfig.OverheadSpace);
            if (across * across + over * over < plan.Space * plan.Space) return true;
        }

        return false;
    }

    /// <summary>
    /// False only when no land of <paramref name="landmass"/> lies within <paramref name="radius"/> of the point at
    /// (<paramref name="dx"/>, <paramref name="dz"/>) from its center. The land lies inside its ellipse grown by the
    /// warp (each warp channel moves a point at most the warp amplitude on its axis; 1.5 covers the diagonal and a
    /// slight noise overshoot); a disc of D lies inside the homothetic ellipse of semi-axes (D / aspect, D), and the
    /// Minkowski sum of two homothetic ellipses is the ellipse of the summed axes, so a point outside that grown
    /// ellipse has no land within the radius.
    /// </summary>
    private static bool MayReach(in SkyIsland landmass, float dx, float dz, float radius)
    {
        var semi = landmass.Radius / SkyIslandConfig.LandmassBoundShare;
        var b = semi * landmass.Aspect;
        var d = semi * SkyIslandConfig.LandmassWarp * 1.5f + radius;
        var cos = MathF.Cos(landmass.Angle);
        var sin = MathF.Sin(landmass.Angle);
        var u = dx * cos + dz * sin;
        var v = -dx * sin + dz * cos;
        var a = semi + d / landmass.Aspect;
        var c = b + d;
        return u * u / (a * a) + v * v / (c * c) < 1f;
    }

    /// <summary>The size class of a landmass, for the sky mobs' difficulty: the bigger, the harder.</summary>
    internal static int TierOf(in SkyIsland landmass) =>
        landmass.Radius >= SkyIslandConfig.LandmassBigTierRadius ? SkyZone.BigTier
        : landmass.Radius >= SkyIslandConfig.LandmassMediumTierRadius ? 1 : 0;

    /// <summary>How many blocks column (x, z) lies in from the warped coast of <paramref name="landmass"/>, along
    /// its short axis, with its long semi-axis: false outside the coast.</summary>
    internal static bool TryGetCoastEdge(in SkyIsland landmass, int x, int z, out float semi, out float edge)
    {
        edge = 0f;
        semi = landmass.Radius / SkyIslandConfig.LandmassBoundShare;
        var dx0 = x - landmass.CenterX;
        var dz0 = z - landmass.CenterZ;
        if (dx0 * dx0 + dz0 * dz0 >= landmass.Radius * landmass.Radius) return false;

        // Warp the point by a coherent noise sampled so one wave spans about the landmass's own size; the
        // offset of the sampling keeps two landmasses from sharing a coast
        var scale = SkyIslandConfig.LandmassWarpWavelengthShare * 600f / semi;
        var ox = landmass.CenterX * 0.013f;
        var oz = landmass.CenterZ * 0.017f;
        var sx = x * scale + ox;
        var sz = z * scale + oz;
        var amp = semi * SkyIslandConfig.LandmassWarp;
        var rx = dx0 + _warpX.GetNoise(sx, sz) * amp;
        var rz = dz0 + _warpZ.GetNoise(sx, sz) * amp;

        var cos = MathF.Cos(landmass.Angle);
        var sin = MathF.Sin(landmass.Angle);
        var u = (rx * cos + rz * sin) / semi;
        var v = (-rx * sin + rz * cos) / (semi * landmass.Aspect);
        var q = u * u + v * v;
        if (q >= 1f) return false;

        edge = (1f - MathF.Sqrt(q)) * semi * landmass.Aspect; // blocks in from the coast, along the short axis
        return true;
    }

    /// <summary>
    /// The cells of <paramref name="landmass"/> in column (x, z), inclusive world y: false outside its outline.
    /// Every column is at least two cells thick, the top at or above the base and the bottom below it. Where a Lost
    /// Garden stands on the landmass, its own plate and hill take over (<see cref="GardenShape.ShapeColumn"/>).
    /// </summary>
    internal static bool TryGetColumn(in SkyIsland landmass, int x, int z, out int bottom, out int top)
    {
        var held = TryGetNaturalColumn(landmass, x, z, out var plateBaseY, out bottom, out top);
        return GardenPlacement.TryOnLandmass(landmass, out var garden)
            ? GardenShape.ShapeColumn(garden, x, z, held, plateBaseY, ref bottom, ref top)
            : held;
    }

    /// <summary><see cref="TryGetColumn"/> before any garden, with the base of the column's plate: what a garden's site is
    /// judged by and blends into.</summary>
    internal static bool TryGetNaturalColumn(in SkyIsland landmass, int x, int z, out int plateBaseY, out int bottom,
        out int top)
    {
        plateBaseY = 0;
        bottom = 0;
        top = -1;
        if (!TryGetCoastEdge(landmass, x, z, out var semi, out var edge)) return false;

        var rim = SkyIslandConfig.LandmassRimWobble * (0.5f + 0.5f * SkyIslands.OutlineNoise.GetNoise(x, z));
        if (edge <= rim) return false;

        // The plate: open sky where it is missing and along its rift, else the land's edge is the nearer of the
        // coast and the rift
        var plate = SkyPlates.At(landmass, x, z);
        if (plate.Missing) return false;
        plateBaseY = plate.BaseY;
        edge = MathF.Min(edge, plate.Border - plate.Rift);
        if (edge <= rim) return false;

        // A high landmass reads its hills and keel elsewhere in the noises (the first band's read them unmoved)
        var nx = landmass.Storey == 0 ? x : x + HighNoiseOffset;
        if (SkyIslands.Organic)
        {
            SkyPlateLand.Shape(plate, landmass.PlateBlocks, edge - rim, nx, z, out bottom, out top);
            return true;
        }

        var er = MathUtils.SmoothStep(0f, 1f, MathUtils.Clamp01(edge / SkyIslandConfig.LandmassTopRamp));
        var hills = 0.5f + 0.5f * _hillNoise.GetNoise(nx, z);
        var detail = 0.5f * (SkyIslands.TopNoise.GetNoise(x, z) + 1f);
        var height = plate.Hills * (0.2f + 0.8f * hills);
        if (plate.Plateau)
        {
            // Terraces that end in a cliff rather than easing down to the base
            height = MathF.Floor(height / SkyIslandConfig.PlateTerraceStep) * SkyIslandConfig.PlateTerraceStep;
            er = MathUtils.Lerp(SkyIslandConfig.PlatePlateauEdgeShare, 1f, er);
        }
        else if (plate.Peak > 0f)
        {
            var cone = MathUtils.Clamp01(1f - plate.SiteDistance / (SkyIslandConfig.PlatePeakRadiusShare * landmass.PlateBlocks));
            height = height * 0.5f + plate.Peak * cone * MathF.Sqrt(cone);
        }

        top = plate.BaseY + (int)((height + SkyIslandConfig.IslandTopDetail * detail) * er + 0.5f);

        var keelRamp = MathF.Min(MathF.Min(semi * landmass.Aspect * 0.9f, SkyIslandConfig.LandmassKeelRamp),
            landmass.PlateBlocks * SkyIslandConfig.PlateKeelRampShare);
        var eu = MathUtils.SmoothStep(0f, 1f, MathUtils.Clamp01(edge / keelRamp));
        var keel = 0.7f + 0.3f * (0.5f + 0.5f * _keelNoise.GetNoise(nx, z));
        var stalactite = SkyIslands.StalactiteNoise.GetNoise(x, z);
        var drip = stalactite > SkyIslandConfig.IslandStalactiteThreshold
            ? (stalactite - SkyIslandConfig.IslandStalactiteThreshold) / (1f - SkyIslandConfig.IslandStalactiteThreshold)
              * SkyIslandConfig.IslandStalactiteMax * MathF.Sqrt(eu)
            : 0f;
        bottom = plate.BaseY - 1 - (int)(plate.Depth * MathF.Pow(eu, 0.8f) * keel + drip);
        return true;
    }
}
