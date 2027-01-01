using System;
using VoxelEngine.WorldGen.RiverCountry;
using VoxelEngine.WorldGen.Volcanoes;
using VoxelEngine.WorldGen.Water;
using VoxelEngine.WorldGen.Water.Grand;
using VoxelEngine.WorldGen.Ranges;

namespace VoxelEngine.WorldGen;

/// <summary>
/// The surface-water model of the 2D terrain half: where water stands in a column (<see cref="WaterLevelAt"/>: sea level for
/// the ocean, a river's own level (sea level, or a ramp stepping down from an elevated great lake), a lake's own rim-chosen
/// surface for a lake, <see cref="NoWater"/> elsewhere), the hashed lake bowls
/// and warped river channels <see cref="TerrainGenerator.Compute"/> carves, and the desert gate that closes them. Lakes come
/// in two tiers, the small hashed ponds here and the rare great lakes of <see cref="GreatLakes"/>, composed in one place,
/// <see cref="SampleSurfaceWater"/>, which every reader of the water fields goes through. A pure
/// function of (x, z) and the seed, read on any worker thread; <see cref="TerrainGenerator"/> forwards its public queries here.
/// </summary>
internal static class WaterBodies
{
    /// <summary>Water level of a column that holds no water at all.</summary>
    public const int NoWater = int.MinValue;

    /// <summary>
    /// The y water in column (x, z) rises to: <see cref="WorldGenerationConfig.SeaLevel"/> for the
    /// ocean, the river's own level (<see cref="SampleSurfaceWater"/>) for a river, the lake's own
    /// surface for a lake, and <see cref="NoWater"/> where the
    /// column holds none. This is the one definition of where water sits, and it is what lets a pond
    /// rest on the ground it was dug into instead of on one global sea level.
    ///
    /// Callers measuring a column's own terrain must pass <see cref="ColumnData.Bed"/>, not
    /// <see cref="ColumnData.Heights"/>: the bed is the profile before a ravine cut it, so a ravine
    /// that merely deepens an otherwise-dry column stays dry instead of flooding as a narrow spike,
    /// while a ravine breaching a lake or river is prevented outright by <see cref="TerrainGenerator.RavineCutFade"/>.
    /// </summary>
    public static int WaterLevelAt(float x, float z) => WaterLevelAt(x, z, out _);

    /// <summary>
    /// <see cref="WaterLevelAt(float, float)"/>, plus whether the surface fluid at that level is lava: a lake or pond
    /// centered in Charred land (<see cref="SampleSurfaceWater"/>'s <c>lavaLake</c>) floods with lava instead of water,
    /// exactly as <see cref="TerrainGenerator.Compute"/> marks the column (<see cref="ColumnData.LavaPool"/>).
    /// </summary>
    public static int WaterLevelAt(float x, float z, out bool lava)
    {
        var oceanWeight = BiomeClassifier.FoldedOceanWeight(x, z, out _, out _, out _);
        var biome = BiomeClassifier.WeightsForOcean(x, z, oceanWeight, out var desertWeight, out _, out _,
            out var swamp, out var mangrove);
        var gate = SurfaceWaterGate(desertWeight);
        var lakeWeight = 0f;
        var lakeSurface = NoWater;
        var riverWeight = 0f;
        var riverLevel = WorldGenerationConfig.SeaLevel;
        var lavaLake = false;
        if (CanHoldSurfaceWater(biome))
            SampleSurfaceWater(x, z, oceanWeight, out lakeWeight, out lakeSurface, out _, out riverWeight,
                out riverLevel, out _, out _, out lavaLake);

        var level = WaterLevelFor(biome, gate, riverWeight, riverLevel, lakeWeight, lakeSurface,
            MathF.Max(swamp, mangrove));
        lava = IsLavaLevel(x, z, oceanWeight, biome, level, lakeSurface, lavaLake, riverLevel);
        return level;
    }

    /// <summary>
    /// Whether a column flooding to <paramref name="level"/> floods with lava: at a lava lake's own surface
    /// (<paramref name="lavaLake"/>, one verdict per lake), or at the river's level past the Charred line
    /// (<see cref="IsLavaRiver"/>), so a river keeps its winding channel into Charred land and runs with lava there. The
    /// sea is never lava. Where the two fluids would meet, the water column is quenched to obsidian
    /// (<see cref="Features.LavaPoolCrust.IsQuenched"/>).
    /// </summary>
    internal static bool IsLavaLevel(float x, float z, float oceanWeight, Biome biome, int level, int lakeSurface,
        bool lavaLake, int riverLevel)
    {
        if (level == NoWater || biome == Biome.Ocean) return false;
        if (level == lakeSurface && lavaLake) return true;
        return level == riverLevel && IsLavaRiver(x, z, oceanWeight);
    }

    /// <summary>Whether a river standing at (x, z) runs with lava: the column lies past the undithered Charred line
    /// (its volcanic province at <see cref="WorldGenerationConfig.VolcanicClassifyThreshold"/>, the line
    /// <see cref="BiomeClassifier.Classify"/> draws and <see cref="IsCharredPool"/> reads at a lake's center). One clean,
    /// deterministic switch per river crossing instead of the dithered border's patches. Never in a Legacy world.</summary>
    internal static bool IsLavaRiver(float x, float z, float oceanWeight) =>
        BiomeClassifier.VolcanicProvince(x, z, oceanWeight) >= WorldGenerationConfig.VolcanicClassifyThreshold;

    /// <summary>
    /// The lake and river fields at (x, z), with both lake tiers composed: the pond bowl of
    /// <see cref="LakeSample"/>, the great lake of <see cref="GreatLakes.Sample"/> and the river channel
    /// of <see cref="RiverWeight"/>, joined by a ramped great lake's outflow channel (the larger of the
    /// two weights). Ponds never reach a great lake's footprint (<see cref="TryLakeSite"/> refuses a pond
    /// near one), so wherever the great lake has weight it is the only lake and its surface and floor
    /// replace the pond's; the river yields to it, scaled by <see cref="GreatLakes.RiverShare"/>, which is
    /// 0 wherever lake water stands, so a channel ends at the shore without a step.
    /// <paramref name="riverLevel"/> is the level the river channel at this column carves toward and
    /// floods to: <see cref="WorldGenerationConfig.SeaLevel"/>, or inside a ramped great lake's footprint
    /// the ramp's level, stepping down from the lake's surface. <paramref name="riverBank"/> is the
    /// highest level a neighbor of this column can hold inside a ramp's bank zone, and
    /// <see cref="NoWater"/> elsewhere. <paramref name="ravineGuard"/> is the great lake's ravine guard
    /// (1 inside an outline or a ramp's bank zone, easing to 0 across the guard band). Outside every
    /// great-lake footprint every out equals the pond and river values exactly, with the river at
    /// <see cref="WorldGenerationConfig.SeaLevel"/>. The biome is not tested here: callers gate on
    /// <see cref="CanHoldSurfaceWater"/> as before.
    /// <para>
    /// Charred land holds no water lake: <paramref name="lavaLake"/> reports that the lake reaching the column is centered
    /// in Charred land (<see cref="IsCharredPool"/>, decided once per lake at its center so a lake never splits into water
    /// and lava), which floods with lava instead of water. Its rivers run on through it and carry lava past the Charred
    /// line (<see cref="IsLavaLevel"/>); only a volcano's cone turns them aside (<see cref="VolcanoRiverGate"/>, which
    /// scales the river weight, the outflow included). <paramref name="oceanWeight"/> is the column's, as the province and
    /// the river's mouth (<see cref="RiverMouth"/>) read it.
    /// </para>
    /// </summary>
    internal static void SampleSurfaceWater(float x, float z, float oceanWeight, out float lakeWeight,
        out int lakeSurface, out int lakeFloor, out float riverWeight, out int riverLevel, out int riverBank,
        out float ravineGuard, out bool lavaLake) =>
        SampleSurfaceWater(x, z, oceanWeight, out lakeWeight, out lakeSurface, out lakeFloor, out riverWeight,
            out riverLevel, out riverBank, out ravineGuard, out lavaLake, out _);

    /// <summary><see cref="SampleSurfaceWater(float, float, float, out float, out int, out int, out float, out int, out int, out float, out bool)"/>,
    /// plus <paramref name="riverReach"/>: the column's distance from the river's center line over the channel's
    /// half-width (under 1 inside the channel, <see cref="float.MaxValue"/> where the river mask is shut), which tells the
    /// seal (<see cref="WaterSeal"/>) the banks just past the channel's last wet column. Outside every great lake's guard a
    /// river with weight stands at its own level (<see cref="HighRivers.LevelAt"/>), which is the sea level wherever its
    /// land is low.</summary>
    internal static void SampleSurfaceWater(float x, float z, float oceanWeight, out float lakeWeight,
        out int lakeSurface, out int lakeFloor, out float riverWeight, out int riverLevel, out int riverBank,
        out float ravineGuard, out bool lavaLake, out float riverReach)
    {
        lavaLake = false;
        riverReach = float.MaxValue;
        if (VolcanoSites.InGuard(x, z))
        {
            lakeWeight = 0f;
            lakeSurface = NoWater;
            lakeFloor = 0;
            riverWeight = 0f;
            riverLevel = WorldGenerationConfig.SeaLevel;
            riverBank = NoWater;
            ravineGuard = 1f;
            return;
        }
        lakeWeight = LakeSample(x, z, out lakeSurface, out lakeFloor, out var pond);
        riverWeight = RiverWeight(x, z, oceanWeight, out riverReach);
        var great = GreatLakes.Sample(x, z, out var greatSurface, out var greatFloor, out ravineGuard,
            out riverLevel, out riverBank, out var outflow, out var greatCell);
        if (outflow > riverWeight) riverWeight = outflow;
        if (riverWeight > 0f) riverWeight *= VolcanoRiverGate(x, z);
        // A great lake's guard keeps its own levels (its ramp, or the sea level); elsewhere the river stands at its own
        if (riverWeight > 0f && ravineGuard <= 0f) riverLevel = HighRivers.LevelAt(x, z);
        // A winding lake's water stands at the sea level and a river yields to it there; ponds and great lakes keep off
        // its footprint (WindingLakes.NearFootprint), so it is the only lake wherever it has weight
        var winding = WindingLakes.Sample(x, z, out var windingFloor, out var windingGuard);
        if (windingGuard > ravineGuard) ravineGuard = windingGuard;
        // A grand lake's water stands there too and the land height already dug its bed, so its floor is the surface. No
        // river runs on through its peninsulas, and its beaches carry a trace of weight
        var grand = GrandLakes.Sample(x, z, out var inGrand, out var grandGuard);
        if (grandGuard > ravineGuard) ravineGuard = grandGuard;
        if (winding > 0f)
        {
            lakeWeight = winding;
            lakeSurface = WorldGenerationConfig.SeaLevel;
            lakeFloor = windingFloor;
            riverWeight = 0f;
            return;
        }
        if (inGrand) riverWeight = 0f;
        if (grand > 0f || inGrand)
        {
            lakeWeight = grand;
            lakeSurface = WorldGenerationConfig.SeaLevel;
            lakeFloor = WorldGenerationConfig.SeaLevel;
            return;
        }
        if (great <= 0f)
        {
            lavaLake = lakeWeight > 0f && IsCharredPool(pond.CenterX, pond.CenterZ);
            // A larger pond may hold an island, which raises its floor over the surface (LakeIslands)
            if (lakeWeight > 0f) lakeFloor = LakeIslands.Floor(pond, x, z, lakeSurface, lakeFloor);
            return;
        }

        lakeWeight = great;
        lakeSurface = greatSurface;
        lakeFloor = greatFloor;
        riverWeight *= GreatLakes.RiverShare(great);
        var lobe = GreatLakes.SiteAt(greatCell.X, greatCell.Z).Lobe0;
        lavaLake = IsCharredPool(lobe.X, lobe.Z);
    }

    /// <summary>
    /// 0..1 share of a river that survives at (x, z): 1 off every volcano's cone, easing to 0 from the cone's foot to
    /// its caldera guard (<see cref="VolcanoShape.InGuard(VolcanoSite, float, float)"/>, where the channel is cut off
    /// outright), so a lava river bends around a cone and dries out up its flank instead of trenching it or ending in a
    /// wall at the guard. Exactly 1 outside the Dynamic profile, which has no volcanoes.
    /// </summary>
    internal static float VolcanoRiverGate(float x, float z)
    {
        var site = VolcanoSites.At(x, z);
        if (!site.Exists) return 1f;
        return MathUtils.SmoothStep(site.CraterRadius + WorldGenerationConfig.VolcanoGuard, site.Radius,
            VolcanoShape.Distance(site, x, z));
    }

    /// <summary>Whether a lake centered at (<paramref name="centerX"/>, <paramref name="centerZ"/>) is a lava lake:
    /// its center classifies as Charred land.</summary>
    internal static bool IsCharredPool(float centerX, float centerZ) =>
        BiomeClassifier.BiomeWeights(centerX, centerZ, out _, out _) == Biome.Charred;

    /// <summary>
    /// Whether a biome is one a lake or a river may stand in: every land biome but the desert
    /// (forest, taiga, frozen, steppe and savanna). The ocean is excluded too, because its water is
    /// the sea itself, which <see cref="WaterLevelFor"/> answers before it asks this. A dry steppe or
    /// savanna still closes its bodies toward a desert through <see cref="SurfaceWaterGate"/>.
    /// </summary>
    internal static bool CanHoldSurfaceWater(Biome biome) =>
        WorldGenerationConfig.LakesAndRiversEnabled && biome is not (Biome.Ocean or Biome.Desert);

    /// <summary>
    /// The level a column with these surface-water weights floods to: the river's own level
    /// (<paramref name="riverLevel"/>, from <see cref="SampleSurfaceWater"/>) where the channel holds
    /// water, raised to the lake's surface where a lake stands higher. Shared by
    /// <see cref="WaterLevelAt"/> and by <see cref="TerrainGenerator.Compute"/>, which evaluates the same weights
    /// itself and stores the result per column, so a stored level is by construction the level the
    /// carve that made the bowl was working toward. A column a wetland shapes (<paramref name="wetland"/> above 0,
    /// <see cref="Wetlands.Wetland"/>) holds water at least up to the sea level, so every pool its sea-level profile
    /// digs is flooded and a hummock (its ground at or over the sea level) stays dry.
    /// </summary>
    internal static int WaterLevelFor(Biome biome, float gate, float riverWeight, int riverLevel, float lakeWeight,
        int lakeSurface, float wetland = 0f)
    {
        if (biome == Biome.Ocean)
            return WorldGenerationConfig.WaterEnabled ? WorldGenerationConfig.SeaLevel : NoWater;
        if (!WorldGenerationConfig.WaterEnabled || !CanHoldSurfaceWater(biome)) return NoWater;

        var level = NoWater;
        if (riverWeight * gate > WorldGenerationConfig.WaterBodyThreshold)
            level = riverLevel;
        if (lakeWeight * gate > WorldGenerationConfig.WaterBodyThreshold && lakeSurface > level)
            level = lakeSurface;
        if (wetland > 0f && WorldGenerationConfig.SeaLevel > level)
            level = WorldGenerationConfig.SeaLevel;
        return level;
    }

    /// <summary>
    /// The river channel's weight in a column of the ocean biome (<paramref name="oceanWeight"/> at or past
    /// <see cref="WorldGenerationConfig.OceanShoreWeight"/>): the same weight <see cref="SampleSurfaceWater(float, float, float, out float, out int, out int, out float, out int, out int, out float, out bool)"/>
    /// gives the land beside it, so <see cref="TerrainGenerator.Compute(int, int)"/> carves one channel across the coast
    /// line and through the beach into the sea. Lakes are left out: one by the shore keeps its own banks. 0 past the mouth
    /// (<see cref="BigWaterConfig.MouthSeaEnd"/>) and in a Legacy world.
    /// </summary>
    internal static float SeaChannel(float x, float z, float oceanWeight)
    {
        if (!WorldGenerationConfig.LakesAndRiversEnabled || RiverMouth.Share(oceanWeight) <= 0f) return 0f;
        // The channel alone first: few shore columns lie in one, and the lakes are dearer to ask
        if (RiverWeight(x, z, oceanWeight, out _) <= 0f) return 0f;
        SampleSurfaceWater(x, z, oceanWeight, out _, out _, out _, out var river, out _, out _, out _, out _);
        return river;
    }

    /// <summary>Whether (x, z) lies in a river's channel where it meets the sea, on either side of the coast line: what a
    /// feature standing in the shallows asks so it never dams the mouth. Never in a Legacy world.</summary>
    internal static bool InRiverMouth(float x, float z)
    {
        var ocean = BiomeClassifier.FoldedOceanWeight(x, z, out _, out _, out _);
        return WorldGenerationConfig.LakesAndRiversEnabled && RiverMouth.Share(ocean) > 0f
               && RiverWeight(x, z, ocean, out _) > 0f;
    }

    /// <summary>Whether the column (x, z) at this height is wet: it sits below the level
    /// <see cref="WaterLevelAt"/> reports. A hot desert stays dry, and a cold lake or river freezes
    /// over instead (see the freezing pass), both because their level is <see cref="NoWater"/>.</summary>
    public static bool IsWaterColumn(int x, int z, int height) => height < WaterLevelAt(x, z);

    /// <summary>
    /// The highest level a lake or river could flood the column (x, z) to, ignoring the biome and its desert gate (which
    /// only ever shut water): the river's level where its channel passes the threshold, raised to the lake's surface where
    /// a lake does, <see cref="NoWater"/> where neither does. An upper bound of <see cref="WaterLevelAt(float, float)"/>
    /// on land, cheap enough for the seal (<see cref="WaterSeal"/>) to ask of a column's four neighbors. The sea and the
    /// wetlands are not counted: they stand at the sea level, which a raised river's reference keeps away from.
    /// </summary>
    internal static int PotentialLevel(float x, float z)
    {
        var ocean = BiomeClassifier.FoldedOceanWeight(x, z, out _, out _, out _);
        SampleSurfaceWater(x, z, ocean, out var lake, out var lakeSurface, out _, out var river, out var riverLevel,
            out _, out _, out _);
        var level = NoWater;
        if (river > WorldGenerationConfig.WaterBodyThreshold) level = riverLevel;
        if (lake > WorldGenerationConfig.WaterBodyThreshold && lakeSurface > level) level = lakeSurface;
        return level;
    }

    /// <summary>
    /// 0..1 multiplicative gate on a surface water body at (x, z): 1 away from a desert, fading to
    /// 0 as the column reaches the desert line (desert weight 0.5). Both the carve in <see cref="TerrainGenerator.Compute"/> and
    /// the flood test in <see cref="IsWaterColumn"/> read it, so a lake or river tapers out and
    /// closes on steppe or savanna ground just before the desert instead of being cut off in a wall.
    /// The fade only covers the last stretch before the line, so lakes elsewhere keep their depth.
    /// </summary>
    internal static float SurfaceWaterGate(float desertWeight) =>
        1f - MathUtils.SmoothStep(WorldGenerationConfig.WaterDesertFadeStart,
            WorldGenerationConfig.WaterDesertFadeEnd, desertWeight);

    /// <summary>Salt of the pond candidates' <see cref="TerrainSites.TryRoll"/> (internal for the cache tests).</summary>
    internal const int LakeSalt = 0x4C414B45;

    // One pond verdict per lake cell, accepted or not. A pure function of (cell, seed), so it lives
    // in the GenerationalCache like the other worldgen caches; sizing knobs in WorldGenerationConfig.
    private static readonly GenerationalCache<(int X, int Z), (bool Accepted, int Surface, int Floor, bool Steep)> PondCache =
        new(WorldGenerationConfig.PondSiteCacheCapacity, WorldGenerationConfig.PondSiteCacheGenerations);

    // Static delegate, not a lambda at the call site: a closure would allocate on every call,
    // hits included, on the generation workers and the LOD builder.
    private static readonly Func<(int X, int Z), (bool Accepted, int Surface, int Floor, bool Steep)> BuildPondSiteFor =
        BuildPondSite;

    /// <summary>The cached pond verdict of lake cell (<paramref name="gx"/>, <paramref name="gz"/>):
    /// <see cref="BuildPondSite"/>, computed once per cell.</summary>
    internal static (bool Accepted, int Surface, int Floor, bool Steep) PondSiteAt(int gx, int gz) =>
        PondCache.GetOrAdd((gx, gz), BuildPondSiteFor);

    /// <summary>Drops every cached pond verdict. Only for <see cref="WorldSeed.Apply"/>, while no worldgen
    /// thread runs: every verdict is a function of the seed.</summary>
    internal static void ResetCaches() => PondCache.Clear();

    /// <summary>
    /// The uncached pond verdict of a lake cell: whether its rolled candidate is a pond
    /// (<see cref="TryLakeSite"/>) and, when it is, the pond's surface and floor and whether it is a steep tarn; <c>default</c> when the
    /// cell rolls no candidate or the site is refused. The spawn clearing is not tested here:
    /// <see cref="LakeSample"/> skips those cells before it asks, and the verdict is the same function
    /// either way.
    /// </summary>
    internal static (bool Accepted, int Surface, int Floor, bool Steep) BuildPondSite((int X, int Z) cell)
    {
        if (!TerrainSites.TryRoll(cell.X, cell.Z, WorldGenerationConfig.LakeCellBlocks, LakeSalt,
                WorldGenerationConfig.LakeChance, WorldGenerationConfig.LakeRadiusSkew, out _, out var centerX,
                out var centerZ, out var size))
            return default;

        var nominal = MathUtils.Lerp(WorldGenerationConfig.LakeMinRadius,
            WorldGenerationConfig.LakeMaxRadius, size);
        return TryLakeSite(centerX, centerZ, nominal, size, out var surface, out var floor, out var steep)
            ? (true, surface, floor, steep)
            : default;
    }

    /// <summary>
    /// 0..1 lake bowl at (x, z), plus the water level and floor of the lake that reaches the column.
    /// One hashed candidate per <see cref="WorldGenerationConfig.LakeCellBlocks"/> cell, offset inside
    /// the cell and sized by a skewed roll, so the world is mostly little ponds with the occasional
    /// broad lake rather than one uniform size. The bowl falls from 1 at the center to 0 at the rim,
    /// so the carve blends back into the ground it was dug from, and the shoreline is the candidate's
    /// radius wobbled by <see cref="TerrainNoise.LakeShapeNoise"/> so it is ragged rather than a circle.
    /// Candidates near the origin are skipped so the spawn is always on dry land. This is the pond
    /// tier only: a candidate near a great lake yields to it (<see cref="TryLakeSite"/>), and
    /// <see cref="SampleSurfaceWater"/> composes the two tiers. Each candidate's verdict (accepted, surface,
    /// floor) comes from the per-cell cache (<see cref="PondSiteAt"/>), asked only for a column inside the
    /// candidate's nominal radius.
    /// </summary>
    internal static float LakeSample(float x, float z, out int surface, out int floor) =>
        LakeSample(x, z, out surface, out floor, out _);

    /// <summary><see cref="LakeSample(float, float, out int, out int)"/>, plus the pond that reaches the column (its
    /// candidate's hash, center, nominal radius and size roll; default where none does).</summary>
    internal static float LakeSample(float x, float z, out int surface, out int floor, out PondCandidate pond)
    {
        pond = default;
        const int cell = WorldGenerationConfig.LakeCellBlocks;
        TerrainSites.CellRange(x, cell, WorldGenerationConfig.LakeMaxRadius, out var gxMin, out var gxMax);
        TerrainSites.CellRange(z, cell, WorldGenerationConfig.LakeMaxRadius, out var gzMin, out var gzMax);
        var best = 0f;
        surface = NoWater;
        floor = 0;

        for (var gx = gxMin; gx <= gxMax; gx++)
        for (var gz = gzMin; gz <= gzMax; gz++)
        {
            if (!TerrainSites.TryRoll(gx, gz, cell, LakeSalt, WorldGenerationConfig.LakeChance,
                    WorldGenerationConfig.LakeRadiusSkew, out var hash, out var centerX, out var centerZ, out var size))
                continue;
            if (MathF.Abs(centerX) < WorldGenerationConfig.LakeSpawnClearRadius
                && MathF.Abs(centerZ) < WorldGenerationConfig.LakeSpawnClearRadius)
                continue;

            var nominal = MathUtils.Lerp(WorldGenerationConfig.LakeMinRadius,
                WorldGenerationConfig.LakeMaxRadius, size);
            var ox = x - centerX;
            var oz = z - centerZ;
            var d2 = ox * ox + oz * oz;

            // A column past `nominal` is out (this cull clips any outward wobble there) without
            // paying for the rim samples that choosing a water level costs.
            if (d2 >= nominal * nominal) continue;
            var site = PondSiteAt(gx, gz);
            if (!site.Accepted) continue;

            var radius = TerrainSites.Wobble(nominal, WorldGenerationConfig.LakeShapeAmplitude,
                TerrainNoise.LakeShapeNoise, x, z);
            if (d2 >= radius * radius) continue;

            var w = MathUtils.SmoothStep(1f - MathF.Sqrt(d2) / radius);
            if (w > best)
            {
                best = w;
                surface = site.Surface;
                floor = site.Floor;
                pond = new PondCandidate(hash, centerX, centerZ, nominal, size, site.Steep);
            }
        }

        return best;
    }

    /// <summary>
    /// Where a lake candidate of this radius puts its water and its floor, or false when the ground
    /// it would stand on is too uneven to hold a pond. Sampling the rim is what keeps the water
    /// enclosed: the surface sits <see cref="WorldGenerationConfig.LakeBankDepth"/> under the lowest
    /// ground on the rim, so every bank is above the water, and the floor is a drop below that which
    /// grows with the lake. A rim that climbs more than
    /// <see cref="WorldGenerationConfig.LakeSiteFlatness"/> is a hillside, and a pond there would
    /// tower over its downhill side, so the candidate is dropped and the terrain keeps the slope.
    /// The rim is read from <see cref="TerrainGenerator.LandHeight"/>, the profile before a river cuts it, so a pond
    /// standing above the waterline is also dropped when a river channel crosses its footprint
    /// (<see cref="RiverCrossesSite"/>): the channel would cut a bank below the pond's surface.
    /// A candidate within <see cref="WorldGenerationConfig.GreatLakePondClearance"/> of an accepted
    /// great lake's footprint (<see cref="GreatLakes.NearAnyFootprint"/>: its guarded outline, or its
    /// river ramp) is dropped first, so the two lake tiers never share a column and never split a surface.
    /// </summary>
    private static bool TryLakeSite(float centerX, float centerZ, float radius, float size,
        out int surface, out int floor, out bool steep)
    {
        steep = false;
        if (VolcanoSites.IntersectsConeDisc(centerX, centerZ, radius))
        {
            surface = 0;
            floor = 0;
            return false;
        }
        // A pond yields to a great lake, so no column belongs to both and no surface is split.
        // Tested first, which also skips the rim samples near a lake.
        if (GreatLakes.NearAnyFootprint(centerX, centerZ, radius + WorldGenerationConfig.GreatLakePondClearance)
            || WindingLakes.NearFootprint(centerX, centerZ, radius + WorldGenerationConfig.GreatLakePondClearance)
            || GrandLakes.NearWater(centerX, centerZ, radius + GrandLakeConfig.FlankReach)
            || RangeSites.IsNear(centerX, centerZ, radius + WorldGenerationConfig.GreatLakePondClearance))
        {
            surface = 0;
            floor = 0;
            return false;
        }

        TerrainSites.RimRange(centerX, centerZ, radius, TerrainGenerator.LandHeightAt, out var rimMin, out var rimMax);

        surface = 0;
        floor = 0;
        if (rimMax - rimMin > SiteFlatness(rimMin)) return false;
        steep = rimMax - rimMin > WorldGenerationConfig.LakeSiteFlatness;
        // A tarn holds water only: a steep bowl fills only its low side, and a Charred pond's dry lava bed would then
        // lie open for the stamps after its crust
        if (steep && IsCharredPool(centerX, centerZ)) return false;

        var depth = MathUtils.Lerp(WorldGenerationConfig.LakeMinDepth,
            WorldGenerationConfig.LakeMaxDepth, size * size);
        surface = (int)MathF.Round(rimMin - WorldGenerationConfig.LakeBankDepth);
        floor = (int)MathF.Round(surface - depth);
        // A pond at or below the river's own waterline cannot spill into the channel, so only an
        // elevated one pays for the river samples.
        if (surface > WorldGenerationConfig.SeaLevel && RiverCrossesSite(centerX, centerZ, radius))
            return false;
        return true;
    }

    /// <summary>How far a pond's rim may climb over its lowest point: <see cref="WorldGenerationConfig.LakeSiteFlatness"/>,
    /// or in a Dynamic world <see cref="HighWaterConfig.TarnFlatness"/> for a mountain tarn, whose lowest rim stands at least
    /// <see cref="HighWaterConfig.TarnMinRim"/> over the sea level (its surface still sits under that lowest point).</summary>
    private static float SiteFlatness(float rimMin) =>
        HighRivers.Active && rimMin >= WorldGenerationConfig.SeaLevel + HighWaterConfig.TarnMinRim
            ? HighWaterConfig.TarnFlatness
            : WorldGenerationConfig.LakeSiteFlatness;

    /// <summary>Blocks between river samples across a lake candidate's footprint, ring to ring and along a ring.</summary>
    internal const float RiverSampleSpacing = 6f;

    /// <summary>Whether a river channel, widened at its mouth, has any weight at (x, z), as a static delegate for the ring
    /// samplers.</summary>
    private static readonly Func<float, float, bool> RiverAt =
        static (x, z) => RiverWeight(x, z) > 0f || InRiverMouth(x, z);

    /// <summary>
    /// Whether a river channel reaches a lake candidate's footprint. The disc is sampled with
    /// concentric rings every <see cref="RiverSampleSpacing"/> blocks of radius (the rim ring
    /// included), each ring holding points no more than that far apart, so neighboring samples sit
    /// closer together than a river channel is wide and a channel cannot slip between them,
    /// whatever the lake's size.
    /// </summary>
    private static bool RiverCrossesSite(float centerX, float centerZ, float radius)
    {
        if (RiverAt(centerX, centerZ)) return true;
        var rings = Math.Max(1, (int)MathF.Ceiling(radius / RiverSampleSpacing));
        for (var ring = 1; ring <= rings; ring++)
            if (TerrainSites.AnyOnRing(centerX, centerZ, radius * ring / rings, RiverSampleSpacing, RiverAt))
                return true;

        return false;
    }

    /// <summary>
    /// How much of its channel a river cuts over land of this forest-profile height: 1 in the lowlands,
    /// where it cuts its full channel, easing to 0 above <see cref="WorldGenerationConfig.RiverLowEnd"/>,
    /// where it is a dry wash. The fade is measured above the river's own level,
    /// <paramref name="riverLevel"/>: at <see cref="WorldGenerationConfig.SeaLevel"/> the measured height is
    /// <paramref name="forestHeight"/> exactly.
    /// </summary>
    internal static float RiverLowland(float forestHeight, int riverLevel) =>
        1f - MathUtils.SmoothStep(WorldGenerationConfig.RiverLowStart, WorldGenerationConfig.RiverLowEnd,
            forestHeight - (riverLevel - WorldGenerationConfig.SeaLevel));

    /// <summary>0..1 river weight: a warped ridge band (|noise| near zero) gated by a rarity mask. The band is
    /// <see cref="WorldGenerationConfig.RiverWidth"/> wide, widened along a big river's stretch and narrowed or widened
    /// along every river's course (<see cref="BigRivers.ChannelWidthAt"/>), whose broader parabola also slopes its banks
    /// more gently.</summary>
    internal static float RiverWeight(float x, float z) => RiverWeight(x, z, out _);

    /// <summary><see cref="RiverWeight(float, float)"/>, plus <paramref name="reach"/>: the ridge over the channel's width
    /// (under 1 inside the channel), <see cref="float.MaxValue"/> past <see cref="HighWaterConfig.RiverNearShare"/>
    /// (<see cref="RiverCountryConfig.ReachShare"/> in the river country, whose shores are wide) of the widest channel or
    /// where the mask is shut.</summary>
    internal static float RiverWeight(float x, float z, out float reach) => RiverWeight(x, z, 0f, out reach);

    /// <summary><see cref="RiverWeight(float, float, out float)"/> in a column of this folded ocean weight, where the river
    /// opens toward the sea (<see cref="RiverMouth"/>). What the terrain and the water level read; the overloads without an
    /// ocean weight are the river's inland field.</summary>
    internal static float RiverWeight(float x, float z, float oceanWeight, out float reach)
    {
        var weight = UndriedRiverWeight(x, z, oceanWeight, out reach);
        if (reach >= 1f) return 0f;
        // A river runs dry at the rim of an alpine region
        var kept = Alps.AlpineRegions.RiverKept(x, z);
        if (kept <= 0f) reach = float.MaxValue;
        return weight * kept;
    }

    /// <summary><see cref="RiverWeight(float, float, float, out float)"/> as if no alpine region dried the river: what the
    /// verdicts an alpine region's own verdict reads must ask (a wild massif's tarn), or the two ask each other without
    /// end.</summary>
    internal static float UndriedRiverWeight(float x, float z, float oceanWeight, out float reach)
    {
        reach = float.MaxValue;
        var widening = RiverMouth.WidthScale(oceanWeight);
        var ridge = RiverRidge(x, z, RiverMouth.MaskOpening(oceanWeight), out var mask);
        if (ridge >= WorldGenerationConfig.RiverWidth * BigRivers.MaxWidthScale * RiverShape.MaxWidthScale
            * (JungleRivers.Weight(x, z) > 0f ? RiverCountryConfig.ReachShare : HighWaterConfig.RiverNearShare) * widening)
            return 0f;

        var width = BigRivers.ChannelWidthAt(x, z, BigRivers.Grade(x, z)) * widening;
        var t = ridge / width;
        reach = t;
        return t >= 1f ? 0f : mask * (1f - t * t);
    }

    /// <summary>0..1 how far (x, z) lies from a river's channel, for a mountain that must leave the river its valley
    /// (<see cref="Ranges.CraggyRanges"/>): 0 on the channel and its banks, 1 well past them or where no river runs.</summary>
    internal static float RiverClearance(float x, float z)
    {
        if (!WorldGenerationConfig.LakesAndRiversEnabled) return 1f;
        var ridge = RiverRidge(x, z, 0f, out var mask);
        if (ridge >= CraggyRangeConfig.RiverFarRidge) return 1f;
        var clear = MathUtils.SmoothStep(CraggyRangeConfig.RiverNearRidge, CraggyRangeConfig.RiverFarRidge, ridge);
        return MathUtils.Lerp(1f, clear, MathUtils.SmoothStep(0f, 0.2f, mask));
    }

    /// <summary>
    /// The river field at (x, z): |warped ridge noise|, 0 on a river's center line, and the rarity
    /// <paramref name="mask"/> that gates it. Returns <see cref="float.MaxValue"/> where the mask is
    /// closed, so every band test against it fails without sampling the ridge. <paramref name="opening"/> raises the
    /// mask's noise (<see cref="RiverMouth.MaskOpening"/>, 0 inland). The jungle's river country opens the mask by itself
    /// and joins its side arms in (<see cref="JungleRivers"/>).
    /// </summary>
    private static float RiverRidge(float x, float z, float opening, out float mask)
    {
        mask = MathUtils.SmoothStep(WorldGenerationConfig.RiverMaskStart,
            WorldGenerationConfig.RiverMaskEnd, TerrainNoise.RiverMask.GetNoise(x, z) + opening);
        var country = JungleRivers.Opening(x, z);
        var own = mask;
        if (country > mask) mask = country;
        if (mask <= 0f) return float.MaxValue;

        var line = RiverLine(x, z);
        return country > 0f ? JungleRivers.WithArms(x, z, line, country, own) : MathF.Abs(line);
    }

    /// <summary>The signed river field: 0 on a river's center line, wherever one is let run.</summary>
    internal static float RiverLine(float x, float z)
    {
        var warpedX = x;
        var warpedZ = z;
        TerrainNoise.RiverWarp.DomainWarp(ref warpedX, ref warpedZ);
        RiverShape.Meander(x, z, ref warpedX, ref warpedZ);
        return TerrainNoise.RiverRidge.GetNoise(warpedX, warpedZ);
    }

    /// <summary>
    /// The forest-profile <paramref name="land"/> with a river's valley pressed into it. A river runs at
    /// its own level near the sea, so cutting its channel straight into land a dozen or more blocks
    /// higher left a narrow trench between walls; instead, over a band <see cref="WorldGenerationConfig.RiverValleyWidth"/>
    /// wide on each side of the channel the land eases down to a floodplain <see cref="WorldGenerationConfig.RiverValleyFloorHeight"/>
    /// above the sea, flat near the channel and rising smoothly back to the untouched land at the band's
    /// edge, so the channel cut later sits a block or two below open banks.
    /// <para>The valley fades out with the river's own fades (the rarity mask, the desert gate, the volcano
    /// gate) and as the land climbs (<paramref name="climb"/>, 1 below <see cref="WorldGenerationConfig.RiverValleyLandStart"/>,
    /// 0 at <see cref="WorldGenerationConfig.RiverValleyLandEnd"/>, which <see cref="TerrainGenerator.Compute"/>
    /// also scales the channel by), so a river heading into high ground climbs a shallowing valley and
    /// dries into a wash. Both fades reach full depth at half their value: by the time the channel is
    /// strong enough to hold water its valley is already fully cut, so the water never ends up at the
    /// bottom of a half-dug trench. It yields to an elevated great lake (<see cref="GreatLakes.RiverValleyShield"/>),
    /// whose rim and raised river ramp are measured on valley-free land. It only ever lowers land, and is
    /// the exact identity outside the band. Toward the sea (<paramref name="oceanWeight"/>) the floodplain opens out with
    /// the channel and the climb is measured on the land the coast has lowered (<see cref="RiverMouth"/>).</para>
    /// </summary>
    internal static float WithRiverValley(float x, float z, float land, float desertWeight, float oceanWeight,
        out float climb)
    {
        var climbed = RiverMouth.ClimbHeight(land, oceanWeight);
        climb = 1f - MathUtils.SmoothStep(WorldGenerationConfig.RiverValleyLandStart,
            WorldGenerationConfig.RiverValleyLandEnd, climbed);
        var floor = WorldGenerationConfig.SeaLevel + WorldGenerationConfig.RiverValleyFloorHeight;
        if (!WorldGenerationConfig.LakesAndRiversEnabled || land <= floor) return land;
        // A raised river (HighRivers) measures its climb from its own level, so only a sea-level world can stop here
        if (climb <= 0f && !HighRivers.Active) return land;

        var ridge = RiverRidge(x, z, RiverMouth.MaskOpening(oceanWeight), out var mask);
        if (ridge >= WorldGenerationConfig.RiverValleyWidth * BigRivers.MaxValleyScale) return land;
        var grade = BigRivers.Grade(x, z);
        var valleyWidth = BigRivers.ValleyWidth(grade);
        if (ridge >= valleyWidth) return land;

        // The floodplain stands over the river's own level, and the climb is measured from it; at the sea level both are
        // exactly the values above
        var lift = ValleyLevel(x, z) - WorldGenerationConfig.SeaLevel;
        if (lift > 0)
        {
            floor += lift;
            climb = 1f - MathUtils.SmoothStep(WorldGenerationConfig.RiverValleyLandStart,
                WorldGenerationConfig.RiverValleyLandEnd, climbed - lift);
            if (land <= floor) return land;
        }
        if (climb <= 0f) return land;

        var fades = mask * SurfaceWaterGate(desertWeight);
        if (fades <= 0f) return land;
        fades *= VolcanoRiverGate(x, z);
        var strength = MathF.Min(1f, 2f * fades) * MathF.Min(1f, 2f * climb);
        if (strength <= 0f) return land;
        strength *= 1f - GreatLakes.RiverValleyShield(x, z);
        if (strength <= 0f) return land;

        // Flat floodplain over the inner share, then a smooth rise whose slope eases to 0 at the
        // band edge. A little of the land's own relief comes back on the floodplain so it is not a
        // table, but only past the channel: across the channel the floor is exactly the floodplain,
        // so its banks stand just over the water instead of walling it in.
        // A big river's stretch widens the band, the channel and the floodplain together (BigRivers); at grade 0
        // every width below is the ordinary one exactly
        var t = ridge / valleyWidth;
        var widthScale = RiverShape.WidthScale(x, z) * RiverMouth.WidthScale(oceanWeight);
        var floodplain = BigRivers.FloodplainShare(grade, widthScale);
        var rise = MathUtils.SmoothStep(floodplain, 1f, t);
        var channel = BigRivers.ChannelWidth(grade) * widthScale;
        var relief = WorldGenerationConfig.RiverFloodplainRelief * MathUtils.SmoothStep(
            channel / valleyWidth, floodplain, t);
        var shape = relief + (1f - relief) * rise;
        return JungleRivers.WithShore(x, z, MathUtils.Lerp(land, floor + (land - floor) * shape, strength),
            WorldGenerationConfig.SeaLevel + lift, ridge / channel, strength);
    }

    /// <summary>The river level a valley at (x, z) is pressed toward: <see cref="HighRivers.LevelAt"/>, but the sea level
    /// inside a great lake's guard, where the valley keeps its old floodplain and yields to the lake
    /// (<see cref="GreatLakes.RiverValleyShield"/>).</summary>
    private static int ValleyLevel(float x, float z)
    {
        var level = HighRivers.LevelAt(x, z);
        if (level == WorldGenerationConfig.SeaLevel) return level;
        GreatLakes.Sample(x, z, out _, out _, out var guard, out _, out _, out _, out _);
        return guard > 0f ? WorldGenerationConfig.SeaLevel : level;
    }

    /// <summary>
    /// 0..1 how strongly a lake (either tier) or river covers (x, z): the max of the two masks of
    /// <see cref="SampleSurfaceWater"/>, gated toward a
    /// desert the same way the carve is. The forest uses it to mark shores, so sand and gravel
    /// appear only where a water body actually is.
    /// </summary>
    public static float SurfaceWaterWeight(float x, float z)
    {
        BiomeClassifier.BiomeWeights(x, z, out var oceanWeight, out var desertWeight);
        SampleSurfaceWater(x, z, oceanWeight, out var lake, out _, out _, out var river, out _, out _, out _, out _);
        return MathF.Max(lake, river) * SurfaceWaterGate(desertWeight);
    }
}
