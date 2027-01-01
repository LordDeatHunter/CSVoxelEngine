using System;
using System.Threading;
using VoxelEngine.WorldGen.Water.Shores;

namespace VoxelEngine.WorldGen.Water.Grand;

/// <summary>
/// The grand lakes of a Dynamic world: rare, kilometers long, wide and deep, in a valley of their own, with peninsulas,
/// spits, headlands, bays and islands along their shores (<see cref="ShoreForms"/>). Like a <see cref="WindingLakes"/>
/// lake one cuts its own basin at the sea level as a late term of the shared land height (<see cref="Shape"/>), so the far
/// LOD, the map, the rivers and every rim sample see it, and its water needs no bank measured for it: all of it, bays
/// included, stands at the sea level and every column past its edge is raised or left over it. Unlike one it also builds
/// its valley: past a meadow the land climbs into mountainsides along part of the shore. Ponds and great lakes keep off it
/// (<see cref="NearWater"/>); a winding lake may run into it, their water being one.
/// <para>
/// Every output is the exact identity in a Legacy world, near the spawn and farther than
/// <see cref="GrandLakeConfig.WallReach"/> from the water.
/// </para>
/// </summary>
internal static class GrandLakes
{
    // A sample's weight on a beach column: under the water threshold, so it marks the shore for sand and floods nothing
    private const float BeachWeight = 0.01f;

    private static bool Active => GrandLakeConfig.GrandLakesEnabled && WorldSeed.Profile == WorldGenProfile.Dynamic
                                                                    && WorldGenerationConfig.LakesAndRiversEnabled;

    private const float MaxReach = GrandLakeVerdict.CellReach;

    private static readonly GenerationalCache<(int X, int Z), GrandLakeSite?> Cache =
        new(GrandLakeConfig.SiteCacheCapacity, GrandLakeConfig.SiteCacheGenerations);

    private static readonly Func<(int X, int Z), GrandLakeSite?> BuildFor = GrandLakeVerdict.Build;
    private static readonly Func<int, int, GrandLakeSite?> SiteOf = SiteAt;
    private static readonly SiteRoll RollOf = static (int gx, int gz, out float x, out float z, out float reach) =>
        reach = GrandLakeVerdict.TryRoll(gx, gz, out _, out x, out z) ? MaxReach : 0f;

    private static int _epoch = 1;
    [ThreadStatic] private static SiteSlots<GrandLakeSite?>? t_slots;
    [ThreadStatic] private static Column t_last;

    // A column against the lake whose water is nearest: Edge the blocks past the water, bays included and land forms not
    // (negative in the lake), and where it lies against the shore forms
    private struct Column
    {
        internal int Epoch;
        internal float X, Z;
        internal GrandLakeSite? Site;
        internal float Edge;
        internal ShoreSample Shore;

        internal readonly bool IsWater => Site is not null && Edge < 0f && Shore.Land >= 0f;
    }

    /// <summary>The cached verdict of cell (<paramref name="gx"/>, <paramref name="gz"/>), null where it holds no lake.</summary>
    internal static GrandLakeSite? SiteAt(int gx, int gz) => Active ? Cache.GetOrAdd((gx, gz), BuildFor) : null;

    /// <summary>Drops every cached verdict. Only for <see cref="WorldSeed.Apply"/>, while no worldgen thread runs.</summary>
    internal static void ResetCaches()
    {
        Cache.Clear();
        Interlocked.Increment(ref _epoch);
    }

    /// <summary>
    /// The land height <paramref name="land"/> at (x, z) with a grand lake and its valley shaped into it. With
    /// <paramref name="raise"/> off the valley's sides stay unraised: the profile the river levels and the great lakes
    /// measure, which a wall beside a river must not lift.
    /// </summary>
    internal static float Shape(float x, float z, float land, bool raise, in GrandLakeClimate climate)
    {
        if (!Active) return land;
        ref readonly var c = ref Locate(x, z);
        if (c.Site is not { } site) return land;
        const float bank = WorldGenerationConfig.SeaLevel + GrandLakeConfig.BankRise;
        if (c.IsWater) return MathF.Min(land, BedAt(site, c));
        var form = bank + (c.Shore.Land < 0f ? c.Shore.Rise : 0f);
        if (c.Edge < 0f) return form;

        var meadow = MeadowAt(x, z, c.Shore);
        var valley = raise ? land + WallAt(x, z, c.Edge, meadow, land, climate) : land;
        var side = MathF.Max(MathF.Min(valley, FlankAt(c.Edge, meadow)), MathF.Min(land, bank));
        side = MathUtils.Lerp(side, land, climate.Range);
        return c.Shore.Land < 0f ? MathF.Max(side, form) : side;
    }

    /// <summary>
    /// The grand-lake water at (x, z): 1 where the column lies under it (it floods to the sea level), a trace on a beach
    /// column beside it, else 0. <paramref name="inside"/> says whether the column lies within the lake's outline, its
    /// peninsulas and islands included, where no river runs; <paramref name="guard"/> is the ravine guard, 1 up to
    /// <see cref="GrandLakeConfig.GuardBlocks"/> past the water and easing to 0 over as many again.
    /// </summary>
    internal static float Sample(float x, float z, out bool inside, out float guard)
    {
        inside = false;
        guard = 0f;
        if (!Active) return 0f;
        ref readonly var c = ref Locate(x, z);
        if (c.Site is null) return 0f;
        inside = c.Edge < 0f;
        guard = 1f - MathUtils.SmoothStep(GrandLakeConfig.GuardBlocks, 2f * GrandLakeConfig.GuardBlocks, c.Edge);
        if (c.IsWater) return 1f;
        var ashore = inside ? -c.Shore.Land : c.Edge;
        return ashore < GrandLakeConfig.BeachBlocks && c.Shore.Slope < GrandLakeConfig.ThinSlope
               && TerrainNoise.GrandLakeBeachNoise.GetNoise(x, z) > GrandLakeConfig.BeachThreshold ? BeachWeight : 0f;
    }

    /// <summary>Whether (x, z) stands on a land form out in a grand lake, and where on it.</summary>
    internal static bool TryForm(float x, float z, out ShoreSample shore)
    {
        shore = ShoreSample.None;
        if (!Active) return false;
        ref readonly var c = ref Locate(x, z);
        if (c.Site is null || c.Edge >= 0f || c.Shore.Land >= 0f) return false;
        shore = c.Shore;
        return true;
    }

    /// <summary>The soil on a column of a shore form: none where a headland's side is steep enough to show the rock, a thin
    /// lip where it is nearly so, and deep enough to root a tree where the form may grow one; <paramref name="soil"/>
    /// unchanged elsewhere.</summary>
    internal static int FormSoil(float x, float z, int soil)
    {
        if (!Active) return soil;
        ref readonly var c = ref Locate(x, z);
        if (c.Site is null || c.Shore.Land >= 0f) return soil;
        // Patches of forest hold on even the steep faces
        var slope = c.Shore.Slope <= 0f ? 0f : c.Shore.Slope * (1f + 0.5f * TerrainNoise.ShoreRaggedNoise.GetNoise(z, x));
        if (slope > GrandLakeConfig.BareSlope) return 0;
        if (slope > GrandLakeConfig.ThinSlope) return Math.Min(soil, 1);
        return c.Edge < 0f && c.Shore.Wood > 0f ? Math.Max(soil, GrandLakeConfig.WoodSoil) : soil;
    }

    /// <summary>Whether a grand lake's water may come within <paramref name="distance"/> of (x, z).</summary>
    internal static bool NearWater(float x, float z, float distance)
    {
        if (!Active) return false;
        TerrainSites.CellRange(x, GrandLakeConfig.CellStep, MaxReach + distance, out var minX, out var maxX);
        TerrainSites.CellRange(z, GrandLakeConfig.CellStep, MaxReach + distance, out var minZ, out var maxZ);
        for (var gx = minX; gx <= maxX; gx++)
        for (var gz = minZ; gz <= maxZ; gz++)
        {
            RollOf(gx, gz, out var cx, out var cz, out var reach);
            reach += distance;
            if ((x - cx) * (x - cx) + (z - cz) * (z - cz) >= reach * reach || SiteAt(gx, gz) is not { } site) continue;
            if (site.Line.Distance(x, z, out _) < site.MaxHalfWidth + distance) return true;
            foreach (var form in site.Shores.Forms)
            {
                var near = form.Reach + GrandLakeConfig.RaggedBlocks + distance;
                if (!form.IsLand && (x - form.CenterX) * (x - form.CenterX) + (z - form.CenterZ) * (z - form.CenterZ) < near * near)
                    return true;
            }
        }
        return false;
    }

    // The bed: falling off from the shore to the lake's depth, held up by the shallows round a low form
    private static float BedAt(GrandLakeSite site, in Column c)
    {
        var depth = (site.Depth - 1f) * (1f - MathF.Exp(c.Edge / GrandLakeConfig.DropBlocks));
        return WorldGenerationConfig.SeaLevel - 1f - MathF.Min(depth, c.Shore.Apron);
    }

    private static float MeadowAt(float x, float z, in ShoreSample shore) => GrandLakeConfig.MeadowBlocks * MathF.Max(
        shore.Meadow, MathUtils.SmoothStep(-0.2f, 0.6f, TerrainNoise.GrandLakeMeadowNoise.GetNoise(x, z)));

    // The highest the ground may stand `edge` blocks from the water, behind a meadow this wide
    private static float FlankAt(float edge, float meadow)
    {
        var past = MathF.Max(0f, edge - meadow);
        return WorldGenerationConfig.SeaLevel + GrandLakeConfig.BankRise + GrandLakeConfig.MeadowSlope * MathF.Min(edge, meadow)
               + past * (GrandLakeConfig.FlankSlope + GrandLakeConfig.FlankCurve * past);
    }

    // How far the valley's side lifts the land `edge` blocks from the water
    private static float WallAt(float x, float z, float edge, float meadow, float land, in GrandLakeClimate climate)
    {
        var share = (1f - MathUtils.SmoothStep(0f, 0.12f, climate.Ocean)) * (1f - MathUtils.SmoothStep(0f, 0.2f, climate.Desert))
                    * (1f - MathUtils.SmoothStep(0f, 0.2f, climate.Wetland)) * (1f - climate.Range)
                    * (1f - MathUtils.SmoothStep(GrandLakeConfig.WallFadeStart, GrandLakeConfig.WallFadeEnd, land));
        if (share <= 0f) return 0f;
        var stretch = TerrainNoise.GrandLakeWallNoise.GetNoise(x, z);
        share *= MathUtils.SmoothStep(GrandLakeConfig.WallMaskStart, GrandLakeConfig.WallMaskEnd, stretch);
        if (share <= 0f) return 0f;
        var ridge = TerrainNoise.GrandLakeRidgeNoise.GetNoise(x, z);
        var start = 0.5f * meadow;
        // Spurs run down toward the water and gullies cut back between them
        var along = edge + GrandLakeConfig.WallSpurBlocks * ridge * MathUtils.SmoothStep(start, start + 80f, edge);
        var climb = MathUtils.SmoothStep(start, GrandLakeConfig.WallCrest, along)
                    * (1f - MathUtils.SmoothStep(GrandLakeConfig.WallCrest, GrandLakeConfig.WallReach, edge));
        share *= climb;
        if (share <= 0f) return 0f;
        share *= WaterBodies.RiverClearance(x, z);
        var height = MathUtils.Lerp(GrandLakeConfig.MinWall, GrandLakeConfig.MaxWall, 0.5f + 0.5f * stretch);
        return share * height * (0.85f + 0.3f * ridge - 0.35f * MathF.Abs(ridge));
    }

    // The land height, the water sample and the soil ask for the same column in turn
    private static ref readonly Column Locate(float x, float z)
    {
        ref var last = ref t_last;
        var epoch = _epoch;
        if (last.Epoch == epoch && last.X == x && last.Z == z) return ref last;
        var found = Find(x, z, epoch);
        // Set after the search, whose verdicts read the land and so this memo
        last = found;
        return ref last;
    }

    private static Column Find(float x, float z, int epoch)
    {
        var best = new Column { Epoch = epoch, X = x, Z = z, Edge = GrandLakeConfig.WallReach, Shore = ShoreSample.None };
        const float clear = GrandLakeConfig.SpawnClear;
        if (x * x + z * z < clear * clear) return best;
        TerrainSites.CellRange(x, GrandLakeConfig.CellStep, MaxReach, out var minX, out var maxX);
        TerrainSites.CellRange(z, GrandLakeConfig.CellStep, MaxReach, out var minZ, out var maxZ);
        var slots = t_slots ??= new SiteSlots<GrandLakeSite?>(RollOf, SiteOf);
        for (var gx = minX; gx <= maxX; gx++)
        for (var gz = minZ; gz <= maxZ; gz++)
        {
            ref var slot = ref slots.At(gx, gz, epoch);
            if (!Within(x - slot.X, z - slot.Z, slot.Reach)) continue;
            if (slots.Judged(ref slot).Site is not { } site) continue;
            if (!Within(x - site.Line.X, z - site.Line.Z, site.Reach)) continue;
            var d = site.Line.Distance(x, z, out var u);
            // A bay lies at most its own reach past the shore
            if (d >= site.MaxHalfWidth + 2f * GrandLakeConfig.WallReach) continue;
            var shore = site.Shores.Sample(x, z);
            var edge = MathF.Min(shore.Water, d - site.HalfWidthAt(u)
                + GrandLakeConfig.RaggedBlocks * TerrainNoise.ShoreRaggedNoise.GetNoise(x, z));
            if (edge >= best.Edge) continue;
            best.Site = site;
            best.Edge = edge;
            best.Shore = shore;
        }
        return best;
    }

    private static bool Within(float dx, float dz, float reach) => dx * dx + dz * dz < reach * reach;
}
