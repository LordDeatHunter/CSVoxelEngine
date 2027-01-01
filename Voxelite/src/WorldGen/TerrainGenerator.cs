using System;
using VoxelEngine.WorldGen.Caves;
using VoxelEngine.WorldGen.DryTowers;
using VoxelEngine.WorldGen.LeaningRocks;
using VoxelEngine.WorldGen.Volcanoes;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Effects.Climate;
using VoxelEngine.WorldGen.Coast;
using VoxelEngine.WorldGen.Desert;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Features.Underground;
using VoxelEngine.WorldGen.Alps;
using VoxelEngine.WorldGen.Anomalies;
using VoxelEngine.WorldGen.Arches;
using VoxelEngine.WorldGen.DesertHollows;
using VoxelEngine.WorldGen.DesertRocks;
using VoxelEngine.WorldGen.Frost;
using VoxelEngine.WorldGen.Funky;
using VoxelEngine.WorldGen.Monoliths;
using VoxelEngine.WorldGen.Ocean;
using VoxelEngine.WorldGen.Passages;
using VoxelEngine.WorldGen.Prows;
using VoxelEngine.WorldGen.Pyramids;
using VoxelEngine.WorldGen.Shrines;
using VoxelEngine.WorldGen.Ranges;
using VoxelEngine.WorldGen.RiverCountry;
using VoxelEngine.WorldGen.Scorch;
using VoxelEngine.WorldGen.Sky;
using VoxelEngine.WorldGen.Spires;
using VoxelEngine.WorldGen.Karst;
using VoxelEngine.WorldGen.Uplands;
using VoxelEngine.WorldGen.Water;
using VoxelEngine.WorldGen.Water.Grand;
using VoxelEngine.WorldGen.Water.Shores;
using VoxelEngine.WorldGen.Wetlands;

namespace VoxelEngine.WorldGen;

/// <summary>
/// The 2D column build of world generation: the terrain palette, each column's land height (<see cref="LandHeight"/>, with
/// its trenches and the highlands and mountain ranges of <see cref="TerrainRelief"/>) and the full <see cref="Compute"/> pass into <see cref="ColumnData"/> (heights with ravines
/// cut in, dirt depth, the cave inputs, water levels, biomes and the corner climate), plus the column queries the rest of
/// the engine calls it by. The biome climate split lives in <see cref="BiomeClassifier"/>, the lakes, rivers and water
/// levels in <see cref="WaterBodies"/> and every noise channel in <see cref="TerrainNoise"/>; the queries here forward to
/// them. Everything is a pure function of (x, z) and the seed, so results are cached per chunk column by
/// <see cref="ColumnCache.Get"/> and shared by the vertical chunk stack and the far LOD, and it is safe to call from any
/// worker thread.
/// </summary>
public static class TerrainGenerator
{
    // The terrain palette: the generator owns the choice of which blocks natural ground is made
    // of, and Chunk only fills its columns with them. Resolved once here so the per-voxel fill
    // and the far LOD both read a cached id instead of hitting the registry.

    /// <summary>Block the top of a dry column is made of.</summary>
    public static readonly ushort SurfaceBlock;

    /// <summary>Block filling the soil band under the surface (and the top of a sea floor).</summary>
    public static readonly ushort SoilBlock;

    /// <summary>Block everything below the soil band is made of.</summary>
    public static readonly ushort RockBlock;

    /// <summary>The frozen tundra's top and shallow soil under its snow, over stone.</summary>
    public static readonly ushort PermafrostBlock;

    /// <summary>Fluid the sea is filled with, up to and including sea level.</summary>
    public static readonly ushort SeaBlock;

    /// <summary>Block dirt touching fresh sea water rots into on the spot.</summary>
    public static readonly ushort MudBlock;

    /// <summary>Block beach columns (see <see cref="IsBeachHeight"/>) are built from.</summary>
    public static readonly ushort SandBlock;
    /// <summary>The lively desert's reddish surface sand (<see cref="DesertZones.RedGroundAt"/>).</summary>
    public static readonly ushort RedSandBlock;

    /// <summary>Block capping beach columns where <see cref="IsGravelPatch"/> holds.</summary>
    public static readonly ushort GravelBlock;

    /// <summary>Block a desert column's soil band is made of, under its surface sand.</summary>
    public static readonly ushort SandstoneBlock;

    /// <summary>Frozen water surface and the frozen biome's ice; the ice-sheet block.</summary>
    public static readonly ushort IceBlock;

    /// <summary>Layered snow block; the snow accumulation pass stamps it.</summary>
    public static readonly ushort SnowBlock;

    /// <summary>Dynamic Charred province surface rock, ash and shallow cinder.</summary>
    public static readonly ushort CharredStoneBlock;
    public static readonly ushort AshBlock;
    public static readonly ushort CinderSoilBlock;

    static TerrainGenerator()
    {
        SurfaceBlock = ContentRegistry.RequireBlock("grass").Id;
        SoilBlock = ContentRegistry.RequireBlock("dirt").Id;
        RockBlock = ContentRegistry.RequireBlock("stone").Id;
        PermafrostBlock = ContentRegistry.RequireBlock("permafrost").Id;
        SeaBlock = ContentRegistry.RequireBlock("water").Id;
        MudBlock = ContentRegistry.RequireBlock("mud").Id;
        SandBlock = ContentRegistry.RequireBlock("sand").Id;
        RedSandBlock = ContentRegistry.RequireBlock("red_sand").Id;
        GravelBlock = ContentRegistry.RequireBlock("gravel").Id;
        SandstoneBlock = ContentRegistry.RequireBlock("sandstone").Id;
        IceBlock = ContentRegistry.RequireBlock("ice").Id;
        SnowBlock = ContentRegistry.RequireBlock("snow").Id;
        CharredStoneBlock = ContentRegistry.RequireBlock("charred_stone").Id;
        AshBlock = ContentRegistry.RequireBlock("ash").Id;
        CinderSoilBlock = ContentRegistry.RequireBlock("cinder_soil").Id;
    }

    /// <summary>
    /// Whether a column's terrain sits below the waterline. This is only the height test: since
    /// land floods only in a lake or river bed, a below-waterline column is not necessarily wet —
    /// ask <see cref="IsWaterColumn"/> for that. A column whose height equals
    /// <see cref="WorldGenerationConfig.SeaLevel"/> is at the line itself and is not below it.
    /// </summary>
    public static bool IsSubmerged(int height) =>
        WorldGenerationConfig.WaterEnabled && height < WorldGenerationConfig.SeaLevel;

    /// <summary>Whether a column height sits in the shoreline band that builds from sand.</summary>
    public static bool IsBeachHeight(int height) =>
        height >= WorldGenerationConfig.SeaLevel - WorldGenerationConfig.BeachBelowSeaLevel
        && height <= WorldGenerationConfig.SeaLevel + WorldGenerationConfig.BeachAboveSeaLevel;

    /// <summary>Whether the beach column at (x, z) is capped with gravel. Pure function of
    /// world position like everything else here, so neighbors agree without shared state.</summary>
    public static bool IsGravelPatch(float x, float z) =>
        TerrainNoise.GravelNoise.GetNoise(x, z) > WorldGenerationConfig.GravelThreshold;

    internal static float MountainRockHeight => WorldSeed.Profile == WorldGenProfile.Dynamic
        ? WorldGenerationConfig.DynamicMountainRockHeight : WorldGenerationConfig.MountainRockHeight;

    /// <summary>
    /// Whether the bare-rock column (x, z) at <paramref name="height"/> wears loose gravel: Dynamic only,
    /// inside a band from just above the rock line to just under <see cref="WorldGenerationConfig.DynamicScreeTopHeight"/>
    /// whose lower and upper edges wander with offset samples of the gravel noise (never a contour line),
    /// on a gravel-noise patch, and only where the land is gentle (no neighbor
    /// <see cref="WorldGenerationConfig.ScreeSlopeProbe"/> blocks away steps more than
    /// <see cref="WorldGenerationConfig.ScreeMaxStep"/>). Pure function of (x, z, height) and the seed.
    /// </summary>
    internal static bool IsScree(int x, int z, int height) =>
        IsScreeCandidate(x, z, height) && IsGentleByProbe(x, z, height);

    /// <summary>The cheap half of <see cref="IsScree"/>: the band and the gravel patch, no neighbor heights.</summary>
    internal static bool IsScreeCandidate(int x, int z, int height)
    {
        if (WorldSeed.Profile != WorldGenProfile.Dynamic) return false;
        var rock = WorldGenerationConfig.DynamicMountainRockHeight;
        var jitter = WorldGenerationConfig.ScreeEdgeJitter;
        // A rock tower's apron is scree at any height
        if (RockTowers.IsApronScree(x, z)) return true;
        // An extreme range's foot sheds scree below the rock line too
        if (height < rock) return IsGravel(x, z) && ExtremeRanges.IsFootBand(x, z);
        if (height > WorldGenerationConfig.DynamicScreeTopHeight + jitter) return false;
        var lower = rock + jitter * 0.5f * (1f + TerrainNoise.GravelNoise.GetNoise(x + 3001f, z - 3001f));
        var upper = WorldGenerationConfig.DynamicScreeTopHeight
                    + jitter * TerrainNoise.GravelNoise.GetNoise(x - 5003f, z + 5003f);
        if (height < lower || height > upper) return false;
        return IsGravel(x, z);
    }

    private static bool IsGravel(int x, int z) =>
        TerrainNoise.GravelNoise.GetNoise(x, z) > WorldGenerationConfig.ScreeThreshold;

    /// <summary>The slope half of <see cref="IsScree"/>, reading the four neighbor heights from
    /// <see cref="LandHeight"/>; the chunk fill reads them from <see cref="ColumnData.Land"/> instead.</summary>
    internal static bool IsGentleByProbe(int x, int z, int height)
    {
        var probe = WorldGenerationConfig.ScreeSlopeProbe;
        return IsGentle(height, LandHeight(x + probe, z, out _, out _, out _, out _),
            LandHeight(x - probe, z, out _, out _, out _, out _),
            LandHeight(x, z + probe, out _, out _, out _, out _),
            LandHeight(x, z - probe, out _, out _, out _, out _));
    }

    /// <summary>Whether no neighbor height steps more than <see cref="WorldGenerationConfig.ScreeMaxStep"/>
    /// from <paramref name="height"/>.</summary>
    internal static bool IsGentle(int height, float east, float west, float south, float north)
    {
        var step = WorldGenerationConfig.ScreeMaxStep;
        return MathF.Abs(east - height) <= step && MathF.Abs(west - height) <= step
               && MathF.Abs(south - height) <= step && MathF.Abs(north - height) <= step;
    }

    /// <summary>Biome at a world column; a pure function of (x, z) like the rest of the 2D half.</summary>
    public static Biome BiomeAt(float x, float z) => BiomeWeights(x, z, out _, out _);

    /// <summary>The dithered surface biome for Dynamic flora; Legacy flora keeps its historical
    /// undithered query even though the old desert material line was dithered.</summary>
    internal static Biome FloraBiomeAt(float x, float z)
    {
        var biome = BiomeWeights(x, z, out var oceanWeight, out var desertWeight);
        if (WorldSeed.Profile != WorldGenProfile.Dynamic) return biome;
        var flora = BiomeClassifier.DitherBiome(x, z, biome, oceanWeight, desertWeight);
        // A sea karst islet's top grows its coast's flora, a lake's wooded head in open country its climate's woodland
        return flora == Biome.Ocean ? KarstIslets.FloraBiome(x, z) : LakeHeads.FloraBiome(x, z, flora);
    }

    /// <summary>The ocean and desert weights and the biome they classify to (<see cref="BiomeClassifier.BiomeWeights(float, float, out float, out float)"/>).</summary>
    public static Biome BiomeWeights(float x, float z, out float oceanWeight, out float desertWeight) =>
        BiomeClassifier.BiomeWeights(x, z, out oceanWeight, out desertWeight);

    /// <summary>0..1 how cold (x, z) is (<see cref="BiomeClassifier.ColdWeight"/>).</summary>
    public static float ColdWeight(float x, float z) => BiomeClassifier.ColdWeight(x, z);

    /// <summary>0..1 how warm (x, z) is (<see cref="BiomeClassifier.WarmWeight"/>).</summary>
    public static float WarmWeight(float x, float z) => BiomeClassifier.WarmWeight(x, z);

    /// <summary>
    /// The climate axes behind the biome ramps, as 0..1, so a palette keyed to them has its
    /// corners on the biome lines (<see cref="BiomeTint"/>). Warmth is 0 fully cold, exactly 0.5
    /// across the temperate band (the cold and warm ramps are exclusive) and 1 fully warm;
    /// wetness reads the two humidity ramps the same way (<see cref="BiomeClassifier.WetnessOf"/>):
    /// 0 fully dry, exactly 0.5 between the dry and the semi-dry ramp (steppe, savanna) and 1 wet.
    /// Raw humidity is two-octave FBm and would never reach the palette corners, hence the ramps.
    /// It reads the very climate sample the biome does (<see cref="BiomeClassifier.SampleClimate"/>),
    /// so colors and biomes agree. A pure function of position like everything else here.
    /// </summary>
    public static void Climate(float x, float z, out float warmth01, out float wetness01)
    {
        WorldgenReads.Note();
        BiomeClassifier.SampleClimate(x, z, out var t, out var h);
        warmth01 = 0.5f * (1f - BiomeClassifier.ColdOf(t)) + 0.5f * BiomeClassifier.WarmOf(t);
        wetness01 = BiomeClassifier.WetnessOf(h);
    }

    /// <summary>
    /// The climate the grass and foliage tint reads (<see cref="BiomeTint"/>): <see cref="Climate"/>, with the
    /// wetness pulled toward 2 (the palettes' marsh row, past the wet row at 1) by the wetland weight's shape share
    /// (<see cref="BiomeClassifier.WetlandWeight"/>, <see cref="Wetland.ShapeShare"/>), so a swamp or a mangrove core
    /// wears the full marsh tint, its fringe fades back continuously and every other column is untouched. The column's stored corner climate is this value, so a client tints from the wire.
    /// </summary>
    public static void TintClimate(float x, float z, out float warmth01, out float wetness01)
    {
        Climate(x, z, out warmth01, out wetness01);
        // An oasis leans its ground wet by its lushness, so its grass and fronds read green in the desert
        var lush = OasisGenerator.LushnessAt((int)MathF.Floor(x), (int)MathF.Floor(z));
        if (lush > 0f) wetness01 = MathUtils.Lerp(wetness01, MathF.Max(wetness01, WorldFeatureConfig.OasisTintWetness), lush);
        if (WorldSeed.Profile != WorldGenProfile.Dynamic) return;
        var wetland = BiomeClassifier.WetlandWeight(x, z, BiomeClassifier.FoldedOceanWeight(x, z, out _, out _, out _));
        if (wetland > 0f) wetness01 += (2f - wetness01) * Wetland.ShapeShare(wetland);
        // The high meadows' grass is a bright, lush green whatever the climate under them
        var meadow = AlpineConfig.TintShare * RangeSites.MeadowTint(x, z);
        if (meadow <= 0f) return;
        warmth01 = MathUtils.Lerp(warmth01, AlpineConfig.TintWarmth, meadow);
        wetness01 = MathUtils.Lerp(wetness01, AlpineConfig.TintWetness, meadow);
    }

    /// <summary>Water level of a column that holds no water at all (<see cref="WaterBodies.NoWater"/>).</summary>
    public const int NoWater = WaterBodies.NoWater;

    /// <summary>The y water in column (x, z) rises to (<see cref="WaterBodies.WaterLevelAt"/>).</summary>
    public static int WaterLevelAt(float x, float z) => WaterBodies.WaterLevelAt(x, z);

    /// <summary>Whether the column (x, z) at this height is wet (<see cref="WaterBodies.IsWaterColumn"/>).</summary>
    public static bool IsWaterColumn(int x, int z, int height) => WaterBodies.IsWaterColumn(x, z, height);

    /// <summary>0..1 gate on a surface water body as the column nears a desert (<see cref="WaterBodies.SurfaceWaterGate"/>).</summary>
    internal static float SurfaceWaterGate(float desertWeight) => WaterBodies.SurfaceWaterGate(desertWeight);

    /// <summary>0..1 how strongly a lake or river covers (x, z) (<see cref="WaterBodies.SurfaceWaterWeight"/>).</summary>
    public static float SurfaceWaterWeight(float x, float z) => WaterBodies.SurfaceWaterWeight(x, z);

    /// <summary>
    /// 0..1 how open the forest at (x, z) is: a clearing or grassy plain rather than woodland.
    /// Trees thin out to none as it rises and the hills flatten a little, so the forest alternates
    /// between rolling woodland and open regions instead of one uniform canopy. Pure function of
    /// (x, z) like the rest of the 2D half, so the tree stamper and any cache agree.
    /// </summary>
    public static float ForestOpenness(float x, float z) =>
        MathUtils.SmoothStep(WorldGenerationConfig.OpennessStart, WorldGenerationConfig.OpennessEnd,
            TerrainNoise.OpennessNoise.GetNoise(x, z));

    /// <summary>
    /// How many blocks a trench lowers the ocean floor at (x, z): a warped ridged band (|n| near
    /// zero) gives the gash line, a rarity mask makes trenches finite, and the parabolic profile
    /// gives steep walls like <see cref="RavineDepthAt"/>. The caller weights it by the ocean
    /// share so a trench only ever cuts underwater.
    /// </summary>
    private static float TrenchDepthAt(float x, float z)
    {
        var mask = MathUtils.SmoothStep(WorldGenerationConfig.TrenchMaskStart,
            WorldGenerationConfig.TrenchMaskEnd, TerrainNoise.TrenchMask.GetNoise(x, z));
        if (mask <= 0f) return 0f;

        var warpedX = x;
        var warpedZ = z;
        TerrainNoise.TrenchWarp.DomainWarp(ref warpedX, ref warpedZ);

        var ridge = MathF.Abs(TerrainNoise.TrenchRidge.GetNoise(warpedX, warpedZ));
        if (ridge >= WorldGenerationConfig.TrenchWidth) return 0f;

        var t = ridge / WorldGenerationConfig.TrenchWidth;
        var depth = WorldSeed.Profile == WorldGenProfile.Dynamic
            ? WorldGenerationConfig.DynamicTrenchDepth : WorldGenerationConfig.TrenchDepth;
        return depth * mask * (1f - t * t);
    }

    /// <summary>OpenSimplex2 noise seeded from the world seed (<see cref="TerrainNoise.MakeNoise"/>).</summary>
    internal static FastNoiseLite MakeNoise(int seedOffset, float frequency, int octaves = 1) =>
        TerrainNoise.MakeNoise(seedOffset, frequency, octaves);

    /// <summary>
    /// One column's land height before any water or ravine is cut into it: the forest, desert-dune
    /// and ocean-ramp profiles blended by the biome weights and clamped above the waterline. A lake
    /// measures this at its own rim to choose where its water sits, so it must stay the exact value
    /// <see cref="Compute"/> carves into. <paramref name="forestHeight"/> is the pre-blend forest
    /// profile, which the river carve reads to dry out as the land climbs; it includes the massifs
    /// and the lone peaks (<see cref="TerrainPeaks.WithMassif"/>, <see cref="TerrainPeaks.WithLonePeak"/>),
    /// so every later carve sees them.
    /// </summary>
    internal static float LandHeight(float worldX, float worldZ, out Biome biome,
        out float oceanWeight, out float desertWeight, out float forestHeight) =>
        LandHeightCore(worldX, worldZ, massifs: true, lonePeaks: true, knolls: true, valley: true,
            out biome, out oceanWeight, out desertWeight, out forestHeight, out _, out _, out _, out _, out _, out _);

    /// <summary><see cref="LandHeight(float, float, out Biome, out float, out float, out float)"/> with the mountain range
    /// standing over the column: what a cliff prow (<see cref="CliffProwScan"/>) reads its wall and its paths from.</summary>
    internal static float LandHeight(float worldX, float worldZ, out CraggyColumn range) =>
        LandHeightCore(worldX, worldZ, massifs: true, lonePeaks: true, knolls: true, valley: true,
            out _, out _, out _, out _, out _, out _, out _, out _, out range, out _);

    /// <summary>
    /// <see cref="LandHeight(float, float, out Biome, out float, out float, out float)"/> without the river valleys (<see cref="WaterBodies.WithRiverValley"/>): what a
    /// great lake measures its site on, so its verdict never reads a valley, which reads the verdicts
    /// (<see cref="GreatLakes.RiverValleyShield"/>). The valley yields wherever that verdict holds, so there
    /// this is the exact value <see cref="Compute"/> carves into. Without the alpine regions as well: no lake stands in one,
    /// and a river's level measured on it would change the river outside.
    /// </summary>
    internal static float ValleyFreeLandHeight(float worldX, float worldZ, out Biome biome,
        out float oceanWeight, out float desertWeight, out float forestHeight) =>
        LandHeightCore(worldX, worldZ, massifs: true, lonePeaks: true, knolls: true, valley: false,
            out biome, out oceanWeight, out desertWeight, out forestHeight, out _, out _, out _, out _, out _, out _, alps: false);

    /// <summary>
    /// The land height without any hashed peak: the relief land a massif's acceptance and rise are
    /// measured from. The massif site factory reads only this, never <see cref="LandHeight"/>, so it
    /// never recurses into itself.
    /// </summary>
    internal static float ReliefLandHeight(float x, float z) =>
        LandHeightCore(x, z, massifs: false, lonePeaks: false, knolls: false, valley: false, out _, out _, out _, out _, out _, out _, out _, out _, out _, out _);

    /// <summary><see cref="ReliefLandHeight(float, float)"/> with the outs of <see cref="LandHeight"/>,
    /// so a caller can compare the two profiles out for out.</summary>
    internal static float ReliefLandHeight(float x, float z, out Biome biome, out float oceanWeight,
        out float desertWeight, out float forestHeight) =>
        LandHeightCore(x, z, massifs: false, lonePeaks: false, knolls: false, valley: false,
            out biome, out oceanWeight, out desertWeight, out forestHeight, out _, out _, out _, out _, out _, out _);

    /// <summary>
    /// <see cref="ReliefLandHeight(float, float)"/> as a (x, z) height function, for the massif rim samples
    /// (<see cref="TerrainSites.RimRange"/>). A static, non-capturing field, so reading it allocates nothing.
    /// </summary>
    internal static readonly Func<float, float, float> ReliefHeightAt =
        static (x, z) => ReliefLandHeight(x, z);

    /// <summary>
    /// The land height with the massifs and without the lone peaks: the profile the lone-peak
    /// flatness test reads. It includes massifs and never lone peaks, so the lone-peak site test
    /// cannot recurse into itself.
    /// </summary>
    internal static float PreFeatureLandHeight(float x, float z) =>
        LandHeightCore(x, z, massifs: true, lonePeaks: false, knolls: false, valley: false, out _, out _, out _, out _, out _, out _, out _, out _, out _, out _);

    /// <summary><see cref="PreFeatureLandHeight(float, float)"/> with the outs of <see cref="LandHeight"/>,
    /// so a caller can compare the two profiles out for out.</summary>
    internal static float PreFeatureLandHeight(float x, float z, out Biome biome, out float oceanWeight,
        out float desertWeight, out float forestHeight) =>
        LandHeightCore(x, z, massifs: true, lonePeaks: false, knolls: false, valley: false,
            out biome, out oceanWeight, out desertWeight, out forestHeight, out _, out _, out _, out _, out _, out _);

    /// <summary>
    /// <see cref="PreFeatureLandHeight(float, float)"/> as a (x, z) height function, for the lone-peak
    /// rim samples (<see cref="TerrainSites.RimRange"/>). A static, non-capturing field, so reading it
    /// allocates nothing.
    /// </summary>
    internal static readonly Func<float, float, float> PreFeatureHeightAt =
        static (x, z) => PreFeatureLandHeight(x, z);

    /// <summary>The body of <see cref="LandHeight"/>, with the massif and lone-peak terms switchable for
    /// <see cref="ReliefLandHeight(float, float)"/> and <see cref="PreFeatureLandHeight(float, float)"/>.</summary>
    private static float LandHeightCore(float worldX, float worldZ, bool massifs, bool lonePeaks, bool knolls, bool valley,
        out Biome biome,
        out float oceanWeight, out float desertWeight, out float forestHeight, out bool bareRock, out float riverClimb,
        out float wetland, out float crackShare, out CraggyColumn craggy, out float beachShare, bool wild = true, bool shelves = true,
        bool alps = true)
    {
        bareRock = false;
        riverClimb = 1f;
        // Forest floor: a broad swell plus a hill mass (a positive-only field gated by the
        // hill mask) so hills rise in patches and open flat valleys run between them. Open
        // regions (see ForestOpenness) flatten the hills and drop their trees, so the
        // forest alternates between rolling woodland and open grass instead of one mass.
        // The relief layer (TerrainRelief) sits on top: a highland lifts the base and steepens
        // the hills, and mountain ranges run only along highlands, lifting the floor well above
        // the hills; the spawn fades both out. Every relief term is exactly neutral where the
        // highland weight is 0. The floor stays above sea level, which is what makes a carved
        // lake or river enclosed.
        var highland = TerrainRelief.HighlandWeight(worldX, worldZ);
        var swell = TerrainNoise.ForestSwellNoise.GetNoise(worldX, worldZ) * WorldGenerationConfig.ForestSwellAmplitude;
        var hillMask = MathUtils.SmoothStep(WorldGenerationConfig.HillMaskStart,
            WorldGenerationConfig.HillMaskEnd, TerrainNoise.HillMaskNoise.GetNoise(worldX, worldZ));
        var hills = 0f;
        // On the open valley floors, where the mask is 0, no hill noise is read
        if (hillMask > 0f)
        {
            var warpedX = worldX;
            var warpedZ = worldZ;
            TerrainNoise.HillWarp.DomainWarp(ref warpedX, ref warpedZ);
            var hill = 0.5f + 0.5f * TerrainNoise.HillNoise.GetNoise(warpedX, warpedZ);
            hills = hill * WorldGenerationConfig.HillAmplitude * hillMask;
        }
        var rough = TerrainNoise.ValleyRoughNoise.GetNoise(worldX, worldZ) * WorldGenerationConfig.ValleyRoughAmplitude;

        // Biome blend: the smooth arid weight flattens the hills of dry and semi-dry land into
        // plains (steppe, savanna, tundra), dunes lift the desert share of the land, then the
        // ocean ramp empties the basins. All are weighted 0..1, so a border lerps between the
        // profiles and comes out as a slope, never a cliff.
        oceanWeight = BiomeClassifier.FoldedOceanWeight(worldX, worldZ, out var preOceanWeight, out var island,
            out var islandRise);
        biome = BiomeClassifier.WeightsForOcean(worldX, worldZ, oceanWeight, out desertWeight, out var aridWeight,
            out var jungleWeight, out var swampWeight, out var mangroveWeight, out var frost, out var beachStrength);
        wetland = MathF.Max(swampWeight, mangroveWeight);
        var hillScale = hillMask <= 0f ? 1f
            : 1f - WorldGenerationConfig.OpennessHillReduction * ForestOpenness(worldX, worldZ);
        hillScale *= 1f - WorldGenerationConfig.DryHillReduction * aridWeight;
        // The jungle is a gently rolling lowland: its weight is exactly 0 elsewhere, so 1 - 0 is an exact
        // identity and every other biome keeps its bits
        hillScale *= 1f - WorldGenerationConfig.JungleHillReduction * jungleWeight;
        // Its river country lies lower and flatter still
        if (JungleRivers.Weight(worldX, worldZ) is > 0f and var country)
        {
            hillScale *= 1f - RiverCountryConfig.HillReduction * country;
            swell *= 1f - RiverCountryConfig.SwellReduction * country;
        }
        // A highland steepens the hills; the arid reduction above still applies, so an arid
        // highland reads as a lifted plateau
        hillScale *= TerrainRelief.HillGain(highland);
        // An extreme range (ExtremeRanges, Dynamic only) climbs out of both the forest and the dune profile
        // toward its summit; its profile is exactly 0 off its line, where both heights pass through untouched
        var range = ExtremeRanges.Profile(worldX, worldZ, preOceanWeight);
        var rangeSummit = range > 0f ? ExtremeRanges.SummitAt(worldX, worldZ, aridWeight) : 0f;
        // The lift goes right after the swell: at a highland weight of 0 it adds an exact 0f,
        // so the float sums keep their association and unmasked land is bit-identical
        var lift = TerrainRelief.HighlandLift(highland);
        var reliefForest = WorldGenerationConfig.ForestBaseHeight + swell + lift
            + hills * hillScale
            + rough
            + TerrainRelief.MountainHeight(worldX, worldZ, highland);
        // The tableland stage cuts the forest and the dune profiles into treads on the same absolute
        // levels; outside its region the mask is exactly 0 and both heights pass through untouched
        var cordillera = WorldSeed.Profile == WorldGenProfile.Dynamic ? TerrainRelief.CordilleraSupport(worldX, worldZ) : 0f;
        var tableland = TerrainShelves.TablelandMask(worldX, worldZ, highland, cordillera, oceanWeight, out var tablelandRise);
        var forestRiser = false;
        var towerRock = false;
        if (WorldSeed.Profile == WorldGenProfile.Dynamic)
        {
            reliefForest += WorldGenerationConfig.CordilleraAmplitude * cordillera;
            // Double hills (Uplands): stacked hills on temperate land; an exact 0f outside its mask
            reliefForest += DoubleHills.HeightDelta(worldX, worldZ,
                new DoubleHillClimate(oceanWeight, desertWeight, aridWeight, jungleWeight, highland, wetland));
            reliefForest += TerrainShelves.HeightDelta(worldX, worldZ, highland, lift);
            reliefForest = TerrainRelief.FlattenValley(worldX, worldZ, reliefForest, cordillera);
            reliefForest = TerrainShelves.WithTablelands(reliefForest, tableland, tablelandRise, out forestRiser);
            // Rock towers (Dolomite massifs, karst towers): the exact identity off every tower
            reliefForest = RockTowers.Apply(worldX, worldZ, reliefForest, out towerRock);
            reliefForest = TerrainPeaks.DynamicSoftCeiling(reliefForest);
            // After the soft ceiling, which would round its horns; its summits stay under the ceiling themselves
            reliefForest = ExtremeRanges.Apply(worldX, worldZ, reliefForest, range, rangeSummit);
        }
        // Massifs (TerrainPeaks) rise from the forest profile alone, after the ranges. WithMassif is
        // the exact identity outside every site's disc, so land outside them is bit-identical. The
        // desert and ocean lerps below dilute a massif or cone continuously. Volcano admission
        // proves zero blend weights for its owned crater, not its whole outer flank.
        forestHeight = massifs ? TerrainPeaks.WithMassif(worldX, worldZ, reliefForest) : reliefForest;
        // Q0 never asks for a volcano: its site factory reads Q0. Q2 and Q3 both see the cone.
        // The existing desert/ocean lerps smoothly dilute a flank crossing their boundaries.
        if (massifs && WorldSeed.Profile == WorldGenProfile.Dynamic)
            forestHeight = VolcanoShape.HeightAt(VolcanoSites.At(worldX, worldZ),
                worldX, worldZ, forestHeight);
        // Lone peaks rise last, on top of the massifs, with the same exact identity outside their discs
        if (lonePeaks) forestHeight = TerrainPeaks.WithLonePeak(worldX, worldZ, forestHeight);
        if (knolls && WorldSeed.Profile == WorldGenProfile.Dynamic)
            forestHeight = TerrainPeaks.WithKnoll(worldX, worldZ, forestHeight);
        // The frozen wasteland's own shape (FrostTerrain): rough plains, spiky ranges and blocky massifs; the exact
        // identity where the frost weight is 0. Before the valley, so a river dries out as it climbs into a range
        forestHeight = FrostTerrain.Apply(worldX, worldZ, forestHeight, frost, out crackShare, out var frostBare);
        // A river's valley is pressed in last, over every peak: the peak sites measure land without it
        // (their factories never reach a great lake through it), and so do the great lakes, which it yields to
        if (valley)
            forestHeight = WaterBodies.WithRiverValley(worldX, worldZ, forestHeight, desertWeight,
                oceanWeight, out riverClimb);
        // Wild massifs (Ranges) lift both profiles toward one surface after the valley, so a river reaching one dries
        // into a wash (its lowland reads this forest height) and no valley presses into a tarn's lip; the identity off
        // every massif. Their verdicts measure the land without them (wild: false)
        var wildColumn = wild ? WildMassifs.Sample(worldX, worldZ) : default;
        forestHeight = wildColumn.Apply(forestHeight);
        // Craggy ranges (Ranges) lift the same profile next: the common mountains, their ledges and hollow floors included.
        // They stand off the sea, deserts, wetlands and river channels by their own gate; the identity off every range
        craggy = wild ? RangeSites.Sample(worldX, worldZ, forestHeight, new CraggyClimate(MathF.Max(oceanWeight, preOceanWeight),
            desertWeight, wetland, biome), alps) : default;
        forestHeight = craggy.Apply(forestHeight);
        var heightF = forestHeight;

        if (desertWeight > 0f)
        {
            // Smooth dunes on the swell, not the forest hills: a desert is its own profile. It
            // takes the highland lift too, so a highland desert does not sit in a basin.
            var dune = WorldGenerationConfig.ForestBaseHeight + swell + lift
                + TerrainNoise.DuneNoise.GetNoise(worldX, worldZ) * WorldGenerationConfig.DuneAmplitude;
            var erg = TerrainErg.Weight(worldX, worldZ, desertWeight);
            if (erg > 0f) dune += TerrainErg.DuneDelta(worldX, worldZ, erg);
            // Sharp-crested ridges over the dead plain desert, flattening into the lively stretches
            dune += DesertZones.RidgeDelta(worldX, worldZ, desertWeight, erg);
            // A sand sea keeps its dunes: the treads fade out across the erg
            dune = TerrainShelves.WithTablelands(dune, tableland * (1f - erg), tablelandRise, out var duneRiser);
            if (desertWeight >= 0.5f) forestRiser = duneRiser;
            var mesaRock = false;
            if (biome is Biome.Desert or Biome.Beach)
                dune = TerrainMesas.WithMesa(worldX, worldZ, dune, desertWeight, out mesaRock);
            dune = ExtremeRanges.Apply(worldX, worldZ, dune, range, rangeSummit);
            dune = wildColumn.Apply(dune);
            bareRock = mesaRock;
            heightF = MathUtils.Lerp(heightF, dune, desertWeight);
        }
        bareRock |= forestRiser;
        // A range's flanks and crests are bare rock: the strata band them and the snow rules cap them by altitude
        bareRock |= ExtremeRanges.IsBare(range) || towerRock || frostBare || (wildColumn.Bare && wildColumn.Fade >= 0.5f)
            || craggy.Surface == CraggySurface.Bare;
        // The alpine dress decides alone, whatever stood there before it
        if (craggy.Alpine) bareRock = craggy.Surface is CraggySurface.Bare or CraggySurface.Pale or CraggySurface.Loose;
        // Lifted land (Uplands): blocks of grass land pushed up whole; the exact identity off every block. Its verdict
        // keeps off the wild massifs and craggy ranges (RangeSites.IsNear), whose own verdicts measure the land without it
        if (wild) heightF = LiftedLand.Apply(worldX, worldZ, heightF, oceanWeight, desertWeight, wetland, range);
        // Foot shelves (Uplands) stand on the finished land, so only the heights with every peak in them carry them: the
        // peaks' own verdicts read land without, and a shelf's verdict reads land without shelves
        if (wild && knolls && shelves) heightF = FootShelves.Apply(worldX, worldZ, heightF);

        // A Dynamic island's share of the land takes its own capped profile, not the inland relief that runs
        // on under the sea; before the ocean lerp, which a saturated island core (folded weight 0) skips
        if (island > 0f && WorldSeed.Profile == WorldGenProfile.Dynamic)
            heightF = TerrainIslands.IslandProfile(heightF, preOceanWeight, island, islandRise);

        if (oceanWeight > 0f)
        {
            var depth = MathF.Pow(oceanWeight, WorldGenerationConfig.OceanDepthExponent);
            var oceanFloor = WorldSeed.Profile == WorldGenProfile.Dynamic
                ? WorldGenerationConfig.DynamicOceanFloorHeight : WorldGenerationConfig.OceanFloorHeight;
            var oceanHeight = MathUtils.Lerp(WorldGenerationConfig.OceanShoreHeight, oceanFloor, depth);
            oceanHeight -= TrenchDepthAt(worldX, worldZ) * oceanWeight;
            if (WorldSeed.Profile == WorldGenProfile.Dynamic)
            {
                var oceanMask = MathUtils.SmoothStep(WorldGenerationConfig.DynamicAbyssMaskStart,
                    WorldGenerationConfig.DynamicAbyssMaskEnd, oceanWeight);
                if (oceanMask > 0f)
                    oceanHeight -= WorldGenerationConfig.DynamicAbyssDepth * oceanMask
                        * MathUtils.SmoothStep(WorldGenerationConfig.DynamicAbyssStart,
                            WorldGenerationConfig.DynamicAbyssEnd,
                            TerrainNoise.AbyssNoise.GetNoise(worldX, worldZ));
            }
            heightF = MathUtils.Lerp(heightF, oceanHeight, oceanWeight);
        }

        // Keep the land above the waterline, but ease the clamp out as the ocean blend
        // takes over. Clamping only while the biome was land put a hard step at the ocean
        // line, because the ocean side never clamped; fading it makes the coast a slope.
        // Lakes and rivers are cut after this, so they still reach below the waterline.
        var shoreClamp = 1f - MathUtils.SmoothStep(WorldGenerationConfig.OceanShoreWeight,
            0.5f, oceanWeight);
        if (shoreClamp > 0f)
            heightF = MathUtils.Lerp(heightF,
                MathF.Max(heightF, WorldGenerationConfig.SeaLevel + 1f), shoreClamp);

        // A sea cliff coast (SeaCliffs) raises its land into a plateau and sinks the sea at its foot, the face on the
        // ocean biome's line; the exact identity off its region, so every other coast keeps its bits
        if (WorldSeed.Profile == WorldGenProfile.Dynamic)
            heightF = SeaCliffs.Shape(worldX, worldZ, heightF, oceanWeight,
                BiomeClassifier.IslandFolded(preOceanWeight, island));

        // A wide beach (WideBeaches) levels its stretch of coast into broad sand and shallows; the identity off every one
        heightF = WideBeaches.Shape(worldX, worldZ, heightF, oceanWeight, beachStrength, out beachShare);
        if (beachShare > 0.5f) bareRock = false;

        // A wetland (Wetlands, Dynamic only) pulls its lowland onto the sea-level marsh after the clamp, so its pools
        // dig under the sea level; its water stands there (WaterBodies.WaterLevelFor). The exact identity where both
        // weights are 0
        if (wetland > 0f)
            heightF = Wetland.Shape(worldX, worldZ, heightF, swampWeight, mangroveWeight);

        // The archipelago shelf lifts a Dynamic floor under an island chain to wadeable water. It runs after the
        // shore clamp and only lifts water below its always-submerged top, so it grows no land (before the clamp,
        // a lifted floor on an island's sand rim would be clamped up into a beach); it is the exact identity
        // outside every footprint and at or above the top, so island land keeps its shape.
        if (oceanWeight > 0f && WorldSeed.Profile == WorldGenProfile.Dynamic)
            heightF = ArchipelagoShelf.Lift(worldX, worldZ, heightF);

        // A grand lake (GrandLakes) and its valley, then a winding lake's gorge (WindingLakes), are pressed in last; the
        // relief site profiles never see them. The valley-free profile leaves the grand lake's mountainsides out
        if (lonePeaks && knolls)
        {
            heightF = GrandLakes.Shape(worldX, worldZ, heightF, valley, new GrandLakeClimate(
                MathF.Max(oceanWeight, preOceanWeight), desertWeight, wetland, MathF.Max(craggy.Fade, wildColumn.Fade)));
            heightF = WindingLakes.Carve(worldX, worldZ, heightF);
        }

        return WorldSeed.Profile == WorldGenProfile.Dynamic
            ? MathF.Min(heightF, craggy.Ceiling) : heightF;
    }

    /// <summary>
    /// <see cref="ReliefLandHeight(float, float)"/> without the wild massifs and the lifted land (which keeps off them):
    /// the land a wild massif's verdict measures its base on, so the verdict never reads the term it feeds.
    /// </summary>
    internal static float WildFreeLandHeight(float x, float z) =>
        LandHeightCore(x, z, massifs: false, lonePeaks: false, knolls: false, valley: false, out _, out _, out _, out _,
            out _, out _, out _, out _, out _, out _, wild: false);

    /// <summary>The land without the foot shelves and the river valleys: what a shelf (<see cref="FootShelves"/>) stands
    /// its top over, so its verdict never reads itself.</summary>
    internal static float ShelfFreeLandHeight(float x, float z) =>
        LandHeightCore(x, z, massifs: true, lonePeaks: true, knolls: true, valley: false, out _, out _, out _, out _,
            out _, out _, out _, out _, out _, out _, shelves: false);

    /// <summary>
    /// <see cref="LandHeight"/> as a (x, z) height function, for the hashed-site rim samples
    /// (<see cref="TerrainSites.RimRange"/>). A static, non-capturing field, so reading it allocates nothing.
    /// </summary>
    internal static readonly Func<float, float, float> LandHeightAt =
        static (x, z) => LandHeight(x, z, out _, out _, out _, out _);

    /// <summary>Computes every 2D input for the chunk column at (chunkX, chunkZ).</summary>
    public static ColumnData Compute(int chunkX, int chunkZ) => Compute(chunkX, chunkZ, waterfalls: true);

    /// <summary>
    /// <see cref="Compute(int, int)"/>, with or without the waterfalls' shaping (<see cref="WaterfallSites.ShapeColumn"/>)
    /// and the funky spires that carry falls of their own (<see cref="SpireColumns"/>, <see cref="SpireFalls.ShapeColumn"/>),
    /// and of the mega arches (<see cref="MegaArchColumns"/>), whose verdicts measure the columns the same way.
    /// A waterfall's verdict measures the columns it would shape with <paramref name="waterfalls"/> false, which never
    /// asks for a waterfall or a spire and so cannot recurse into the verdict being built.
    /// </summary>
    internal static ColumnData Compute(int chunkX, int chunkZ, bool waterfalls) =>
        Compute(chunkX, chunkZ, waterfalls, WholeColumn, out _)!;

    // Compute's point for the whole chunk column
    private const int WholeColumn = -1;

    /// <summary>
    /// The height <see cref="Compute(int, int)"/> gives world column (<paramref name="x"/>, <paramref name="z"/>) before
    /// the passes that fold rock forms into the finished chunk column, for the cost of that one point; false when the
    /// funky terrain shapes it, which reads the whole chunk column. <see cref="GroundPoints"/> owns when this is the
    /// final height.
    /// </summary>
    internal static bool TryComputePoint(int x, int z, out int height)
    {
        Compute(x >> Chunk.SizeShift, z >> Chunk.SizeShift, true, PointOf(x, z), out var ground);
        height = ground.Height;
        return !ground.Funky;
    }

    /// <summary>
    /// A row the final height of world column (<paramref name="x"/>, <paramref name="z"/>) stands at or over, whatever the
    /// passes that fold rock forms in add, unless a waterfall's slot, an anomaly or a desert sinkhole cuts it: the height
    /// itself nearly everywhere, the foot of its band where the funky terrain shapes it. Judges none of those three.
    /// </summary>
    internal static int ComputeLowest(int x, int z)
    {
        Compute(x >> Chunk.SizeShift, z >> Chunk.SizeShift, false, PointOf(x, z), out var ground);
        return ground.Lowest;
    }

    /// <summary>The cave entrance weight at (<paramref name="x"/>, <paramref name="z"/>) by its noise alone: the most a
    /// column's <see cref="ColumnData.EntranceWeight"/> can be, which the shore, water and sites only ever lower.</summary>
    internal static float MostEntranceWeight(float x, float z) => MathUtils.SmoothStep(WorldGenerationConfig.EntranceStart,
        WorldGenerationConfig.EntranceEnd, TerrainNoise.EntranceNoise.GetNoise(x, z));

    private static int PointOf(int x, int z) => ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask);

    // One point's ground: its height before the form passes, whether the funky terrain still reshapes it, and the row no
    // pass but a cut takes it under
    private readonly record struct PointGround(int Height, bool Funky, int Lowest);

    // The one column build: the whole chunk column (WholeColumn), or only its point (x << SizeShift | z), which returns
    // no column
    private static ColumnData? Compute(int chunkX, int chunkZ, bool waterfalls, int point, out PointGround ground)
    {
        ground = default;
        // A point's build holds that point alone, at index 0
        var whole = point == WholeColumn;
        var count = whole ? Chunk.Size * Chunk.Size : 1;
        var (firstX, lastX) = whole ? (0, Chunk.Size - 1) : (point >> Chunk.SizeShift, point >> Chunk.SizeShift);
        var (firstZ, lastZ) = whole ? (0, Chunk.Size - 1) : (point & Chunk.SizeMask, point & Chunk.SizeMask);
        var heights = new int[count];
        var bed = new int[count];
        var dirtDepth = new byte[count];
        var entrance = new float[count];
        var intensity = new float[count];
        var biomes = new Biome[count];
        var waterLevel = new int[count];
        var oasis = new bool[count];
        var lavaPool = new bool[count];
        var oilPool = new bool[count];
        var land = new float[count];
        float[]? funkWeight = null;
        ShoreColumn[]? shore = null;
        float[]? cliffStrength = null;
        float[]? cliffOcean = null;
        ScorchSurface[]? scorchCover = null;
        RiverGround[]? riverGround = null;
        var ranges = new RangeColumns(count);
        CrackWaterMemo? crackWater = null;
        var beforeScorch = int.MaxValue;

        var baseX = (float)chunkX * Chunk.Size;
        var baseZ = (float)chunkZ * Chunk.Size;
        // The worldgen anomalies reaching this chunk column (none in a Legacy world, and none in the waterfall probe's
        // columns, which the verdicts of the features the anomalies keep clear of measure)
        var anomalies = waterfalls ? AnomalyColumns.Gather(chunkX, chunkZ) : null;
        // Asked once for the chunk column: few hold any of these sites, and no lookup is free
        var (minX, minZ) = ((int)baseX, (int)baseZ);
        var (maxX, maxZ) = (minX + Chunk.Size - 1, minZ + Chunk.Size - 1);
        var spireFalls = waterfalls && SpireFalls.Meets(minX, minZ, maxX, maxZ);
        // A single point leaves the waterfalls to its own lookup (ShapeColumn), which judges fewer of their cells
        var cliffFalls = waterfalls && (!whole || WaterfallSites.Meets(minX, minZ, maxX, maxZ));
        var oases = OasisGenerator.Meets(minX, minZ, maxX, maxZ);
        var springs = WorldFeatureConfig.HotSpringsEnabled && HotSpringGenerator.Meets(minX, minZ, maxX, maxZ);
        var oilPools = OilPools.Meets(minX, minZ, maxX, maxZ);
        var saltFlats = SaltFlats.Meets(minX, minZ, maxX, maxZ);
        var earthPillars = EarthPillars.MayReachChunk(chunkX, chunkZ);
        var pyramids = PyramidPlacement.MayReachChunk(chunkX, chunkZ);
        var shrines = JungleShrinePlacement.MeetsSurface(minX, minZ, maxX, maxZ);
        var ergCore = TerrainErg.IsCore(chunkX, chunkZ);

        for (var x = firstX; x <= lastX; x++)
        {
            var worldX = x + baseX;
            for (var z = firstZ; z <= lastZ; z++)
            {
                var worldZ = z + baseZ;
                var i = whole ? (x << Chunk.SizeShift) | z : 0;

                var heightF = LandHeightCore(worldX, worldZ, massifs: true, lonePeaks: true, knolls: true, valley: true,
                    out var biome, out var oceanWeight, out var desertWeight, out var forestHeight, out var bareRock,
                    out var riverClimb, out var wetland, out var crackShare, out var crag, out var beachShare);
                land[i] = heightF;
                var volcano = WorldSeed.Profile == WorldGenProfile.Dynamic
                    ? VolcanoSites.At(worldX, worldZ) : default;
                var calderaGuard = VolcanoShape.InGuard(volcano, worldX, worldZ);

                // Surface water: a lake is a bowl around its own water level and a river a channel
                // down to its own level, each returning to un-carved ground at its edge, so the
                // water is enclosed by its own banks. A river also fades out as the local land
                // climbs, so it dries into a wash uphill instead of gorging a hillside. Every land
                // biome but the desert, gated toward a desert so a body closes before the biome
                // line instead of ending in a wall.
                var gate = SurfaceWaterGate(desertWeight);
                var lakeWeight = 0f;
                var lakeSurface = NoWater;
                var lakeFloor = 0;
                var riverWeight = 0f;
                var riverLevel = WorldGenerationConfig.SeaLevel;
                var riverBank = NoWater;
                var ravineGuard = 0f;
                var lavaLake = false;
                var riverReach = float.MaxValue;
                if (WaterBodies.CanHoldSurfaceWater(biome))
                    WaterBodies.SampleSurfaceWater(worldX, worldZ, oceanWeight, out lakeWeight, out lakeSurface,
                        out lakeFloor, out riverWeight, out riverLevel, out riverBank, out ravineGuard, out lavaLake,
                        out riverReach);
                else if (biome == Biome.Ocean)
                    // A river runs on through the beach into the sea; a lake by the shore keeps its banks
                    riverWeight = WaterBodies.SeaChannel(worldX, worldZ, oceanWeight);

                if (lakeWeight > 0f)
                {
                    // Never fills ground the lake already sits below: on a slope the bowl only
                    // ever digs, and where the land is lower the water simply covers it, the
                    // same way an ocean would. A floor over the surface is a pond island's crest.
                    var target = LakeIslands.CarveTarget(lakeFloor, lakeSurface, heightF);
                    heightF = MathUtils.Lerp(heightF, target, lakeWeight * gate);
                }

                if (riverWeight > 0f)
                {
                    var lowland = WaterBodies.RiverLowland(forestHeight, riverLevel);
                    var river = RiverMouth.Strength(riverWeight * gate * lowland * riverClimb, oceanWeight);
                    // A river through a wetland stays a marsh channel, never deeper than the marsh's own pools
                    var riverBed = riverLevel - BigRivers.BedDepth(worldX, worldZ, riverLevel, RiverMouth.Share(oceanWeight));
                    if (wetland > 0f)
                        riverBed = MathF.Max(riverBed, WorldGenerationConfig.SeaLevel - WetlandConfig.MaxPoolDepth);
                    var carved = MathUtils.Lerp(heightF, riverBed, river);
                    // The sea's floor may lie deeper than the river's bed: past the coast line the channel only digs, and
                    // never through the wadeable shelf under an island chain
                    if (river > 0f)
                        heightF = biome == Biome.Ocean
                            ? MathF.Min(heightF, ArchipelagoShelf.Lift(worldX, worldZ, carved))
                            : carved;
                }

                waterLevel[i] = WaterBodies.WaterLevelFor(biome, gate, riverWeight, riverLevel, lakeWeight,
                    lakeSurface, wetland);
                // A lake centered in Charred land, and a river past the Charred line, flood with lava (an oasis, a
                // spring or a caldera that takes the column over below clears the mark with the level it replaces)
                lavaPool[i] = WaterBodies.IsLavaLevel(worldX, worldZ, oceanWeight, biome, waterLevel[i], lakeSurface,
                    lavaLake, riverLevel);

                // A dry column beside a great lake's ramp water must stand at least at the highest
                // level a neighbor can hold, or the step between two ramp levels would expose a
                // water wall. It only ever raises dry ground, so it opens no new leak.
                var top = (int)heightF;
                if (riverBank > top && top >= waterLevel[i] && GreatLakes.RampRiverBeside(worldX, worldZ))
                    heightF = riverBank;

                // An oasis: a hashed deep-desert site levels its basin round its irregular pond and floods the
                // pond at its one surface; its green ring's columns are marked (the fill and the far LOD wear grass)
                var oasisLush = 0f;
                if (oases && OasisGenerator.TryGetSite((int)worldX, (int)worldZ, out var oasisSite))
                {
                    oasisLush = OasisGenerator.Lushness(oasisSite, (int)worldX, (int)worldZ);
                    heightF = OasisGenerator.ShapeColumn(oasisSite, (int)worldX, (int)worldZ, heightF, out var pond);
                    oasis[i] = !pond && OasisGenerator.IsGrass(oasisSite, (int)worldX, (int)worldZ);
                    waterLevel[i] = pond ? oasisSite.Surface : NoWater;
                    lavaPool[i] = false;
                }

                // A hot spring: a cold, hashed site carves its bowl (and the bank round it) and floods the bowl to its
                // own level, which SnowGenerator never freezes; ravines, canyons and cave mouths keep off the footprint.
                // A desert oil pool is the same bowl holding oil (OilPools), kept off by the same guard. The probe columns
                // (waterfalls false) keep a pool or a flat a desert hollow swallows, since the hollows' verdicts read them
                var poolGuard = false;
                if (springs && HotSpringGenerator.TryGetSite((int)worldX, (int)worldZ, out var spring))
                {
                    poolGuard = true;
                    heightF = spring.ShapeColumn((int)worldX, (int)worldZ, heightF, out var springWater);
                    if (springWater)
                    {
                        waterLevel[i] = spring.Level;
                        lavaPool[i] = false;
                    }
                }
                else if (oilPools && (waterfalls ? OilPools.TryGetWritten((int)worldX, (int)worldZ, out var oilSite)
                             : OilPools.TryGetSite((int)worldX, (int)worldZ, out oilSite)))
                {
                    poolGuard = true;
                    heightF = oilSite.ShapeColumn((int)worldX, (int)worldZ, heightF, out var oil);
                    if (oil)
                    {
                        waterLevel[i] = oilSite.Level;
                        lavaPool[i] = false;
                        oilPool[i] = true;
                    }
                }
                // A salt flat levels its pan and slopes the sand round it, under the same guard
                else if (saltFlats && (waterfalls ? SaltFlats.TryGetWritten((int)worldX, (int)worldZ, out var flat)
                             : SaltFlats.TryGetSite((int)worldX, (int)worldZ, out flat)))
                {
                    poolGuard = true;
                    heightF = flat.ShapeColumn((int)worldX, (int)worldZ, heightF);
                }

                // A wild massif's tarn (WildMassifs): the height term already dug its bowl and raised its moraine lip, so
                // its water columns flood to its one surface; ravines and canyons keep out of the whole guard
                var tarnGuard = false;
                if (WildMassifs.TarnAt(worldX, worldZ, out var tarnSurface, out var tarnWater))
                {
                    tarnGuard = true;
                    if (tarnWater)
                    {
                        waterLevel[i] = tarnSurface;
                        lavaPool[i] = false;
                    }
                }

                // Exact integer-column admission makes every owned caldera column non-ocean,
                // non-desert and Charred. Pin its *final* surface after ordinary lake, bank,
                // oasis and spring composition; the stamp uses this stored height, not a
                // nominal pre-blend summit. The guard is wider than the owned lake.
                if (VolcanoShape.InCrater(volcano, worldX, worldZ))
                {
                    heightF = VolcanoShape.CraterFloorAt(volcano, worldX, worldZ);
                    waterLevel[i] = NoWater;
                    lavaPool[i] = false;
                    oasis[i] = false;
                    biome = Biome.Charred;
                }

                var height = (int)heightF;

                // A Dynamic coast column: its shore kind, and on a cliff stretch the wall into the sea. A river
                // mouth or a lake keeps its own banks, so the cliff fades out where surface water covers the column
                if (CoastShores.InBand(oceanWeight))
                {
                    var coastLand = CoastShores.LandBiomeAt(worldX, worldZ);
                    var kind = CoastShores.KindAt(worldX, worldZ, coastLand, out var cliff);
                    // A wide beach is sand down into its shallows, and no cliff cuts it
                    if (beachShare > 0.25f) kind = ShoreKind.Sand;
                    cliff *= 1f - beachShare;
                    (shore ??= new ShoreColumn[count])[i] = new ShoreColumn(kind, coastLand);
                    cliff *= 1f - MathUtils.SmoothStep(0f, 0.25f, MathF.Max(lakeWeight, riverWeight) * gate);
                    height = CoastShores.WithCliff(worldX, worldZ, height, oceanWeight,
                        cliff * TerrainRelief.DynamicSpawnClear(worldX, worldZ));
                }

                // A sea stack: a hashed site in the shallow ocean raises the column into a tapered
                // rock pillar, part of the heightmap so the far LOD reads it too
                if (WorldFeatureConfig.SeaStacksEnabled)
                {
                    var stackTop = SeaStackGenerator.TopAt((int)worldX, (int)worldZ, height, biome);
                    if (stackTop > height) height = stackTop;
                }

                // The deep-ocean relief only lifts the floor. Its weight/depth fades reach zero before
                // the no-cut admission boundaries, and the final bed/height and generated LOD share
                // this result. Legacy and every non-sea column return the incoming height exactly.
                if (WorldSeed.Profile == WorldGenProfile.Dynamic)
                {
                    var reliefTop = OceanRelief.TopAt((int)worldX, (int)worldZ, height, biome,
                        waterLevel[i], oceanWeight);
                    if (reliefTop > height) height = (int)MathF.Floor(reliefTop);
                }

                // A ramp bank or a shallow-sea stack cannot lift a Dynamic column past the
                // terrain ceiling after the forest profile has already been bounded.
                if (WorldSeed.Profile == WorldGenProfile.Dynamic)
                    height = Math.Min(height, (int)crag.Ceiling);

                // A great lake's guard 1 maps to the threshold, so a ravine has no cut at the lake's
                // outline or across its river ramp's bank zone, and tapers in across the guard band
                // instead of cutting a bank, a raised ramp bank or an island below the water.
                var surfaceWater = MathF.Max(lakeWeight, riverWeight) * gate;
                var guarded = ravineGuard * WorldGenerationConfig.WaterBodyThreshold;
                if (guarded > surfaceWater) surfaceWater = guarded;
                if (calderaGuard || tarnGuard || poolGuard) surfaceWater = WorldGenerationConfig.WaterBodyThreshold;
                // A ravine or canyon never cuts a wetland's marsh (it would drain its pools into a gorge)
                if (wetland > 0f) surfaceWater = MathF.Max(surfaceWater, WorldGenerationConfig.WaterBodyThreshold);
                // Nor a wide beach, which a gorge would split into dry trenches
                if (beachShare > 0f) surfaceWater = MathF.Max(surfaceWater, beachShare * WorldGenerationConfig.WaterBodyThreshold);
                // Nor a craggy range, whose ledges and hollows it would cut through; it runs out on the foot
                if (crag.Exists) surfaceWater = MathF.Max(surfaceWater, crag.Fade * WorldGenerationConfig.WaterBodyThreshold);

                // Sampled once and reused: the same value cuts the ravine into the heightmap and
                // decides how much soil is left on the column.
                var ravineDepth = WorldGenerationConfig.RavinesEnabled
                    ? (int)(RavineDepthAt(worldX, worldZ) * RavineCutFade(oceanWeight, surfaceWater))
                    : 0;
                var canyonDepth = WorldSeed.Profile == WorldGenProfile.Dynamic
                    ? TerrainCanyons.CutDepth((int)worldX, (int)worldZ, height - ravineDepth, waterLevel[i],
                        oceanWeight, RavineCutFade(oceanWeight, surfaceWater))
                    : 0;
                var crackDepth = 0;
                if (crackShare > 0f)
                    crackDepth = FrostCrackDepth(worldX, worldZ, crackShare, RavineCutFade(oceanWeight, surfaceWater),
                        waterLevel[i], crackWater ??= CrackWaterMemo.ForChunk((int)baseX, (int)baseZ));
                var totalCut = ravineDepth + canyonDepth + crackDepth;
                if (waterLevel[i] == NoWater) totalCut = ShoreCut(worldX, worldZ, height, totalCut);

                bed[i] = height;
                heights[i] = height - totalCut;

                // Water above the sea level stands walled in (WaterSeal): a bank lower than raised water beside it rises
                // to it, and a step pours over as a cascade (ElevatedWaterSeal). The identity at the sea level
                WaterSeal.Shape(worldX, worldZ, lakeWeight * gate, lakeSurface, riverLevel, riverReach, ravineGuard,
                    ref bed[i], ref heights[i], waterLevel[i]);

                // A waterfall cuts its slot into the final column and walls its spring in (WaterfallSites)
                var waterfall = cliffFalls && WaterfallSites.ShapeColumn((int)worldX, (int)worldZ, ref bed[i], ref heights[i],
                    ref waterLevel[i]);
                // A spire's fall joins its sheet to the water the same way (SpireFalls)
                if (spireFalls && !waterfall)
                    waterfall = SpireFalls.ShapeColumn((int)worldX, (int)worldZ, ref bed[i], ref heights[i], ref waterLevel[i]);
                if (waterfall) lavaPool[i] = false;

                var dirt = WorldGenerationConfig.DirtDepthBase
                           + WorldGenerationConfig.DirtDepthVariation * TerrainNoise.DirtNoise.GetNoise(worldX, worldZ);
                var soil = Math.Clamp((int)MathF.Round(dirt), 1, 8);
                // A lifted block's rim keeps a thin lip of soil so its wall shows rock (Uplands)
                soil = LiftedLand.WallSoil(worldX, worldZ, soil);
                // And a grand lake's headlands show theirs where they drop into the water
                soil = GrandLakes.FormSoil(worldX, worldZ, soil);
                // A foot shelf's boulder wall is bare rock
                var shelf = FootShelves.Sample(worldX, worldZ);
                var onShelf = shelf.Exists && heights[i] == (int)MathF.Floor(shelf.Height);
                if (onShelf && shelf.Rock) soil = 0;

                // Ravine walls are exposed rock, not stacked grass/dirt terraces: strip the soil
                // entirely once the column is cut deep enough, and thin it toward the rim so the
                // transition fades in. Above the cutoff this stays >= 1, so 0 only ever means
                // "bare stone column" to Chunk.GenerateColumn.
                if (totalCut >= WorldGenerationConfig.RavineBareStoneDepth)
                    soil = 0;
                else if (totalCut > 0)
                    soil = Math.Min(soil, WorldGenerationConfig.RavineBareStoneDepth - totalCut);

                // A grass-biome peak above the rock line is bare stone too, so a high crest reads as
                // a rocky mountain instead of another tree-covered hill. Read off the final heightmap
                // (heights[i], ravines included) so the far LOD's rock cap agrees.
                if (BiomeTraits.ShowsBareRock(biome) && heights[i] >= MountainRockHeight
                    && !(crag.Surface == CraggySurface.Green && heights[i] < CraggyRangeConfig.GreenTopHeight)
                    && crag.Surface != CraggySurface.Turf)
                    soil = 0;
                // A mesa wall or a tableland riser is bare rock (the arid strata stamp onto it)
                // A craggy range's shoulders and ledges carry a thin soil, so their edges show rock and not a bank of dirt
                if (crag.Surface == CraggySurface.Green) soil = Math.Min(soil, CraggyRangeConfig.GreenSoil);
                if (crag.Surface == CraggySurface.Turf) soil = Math.Min(soil, AlpineConfig.TurfSoil);
                // A grand lake's land forms replace the ground the relief bared
                if (bareRock && !oasis[i] && heights[i] >= waterLevel[i] && !GrandLakes.TryForm(worldX, worldZ, out _)) soil = 0;
                // The entire accepted erg column owns its sand cover, including canyon cuts.
                if (ergCore) soil = Math.Max(soil, 1);
                if (biome == Biome.Charred && VolcanoShape.InCrater(volcano, worldX, worldZ)) soil = 0;

                // The shattered scorchlands (ScorchRelief): fissures, broken plateaus, craters, ridges, sinkholes and
                // dunes over deep Charred land; the identity wherever the strength is 0 and on a column that already
                // holds a lake, pond or river level (its level is the far LOD's pure one and stays so)
                var scorch = waterfall || waterLevel[i] != NoWater ? 0f
                    : ScorchStrength.Of(worldX, worldZ, biome, oceanWeight, desertWeight, surfaceWater, volcano);
                if (scorch > 0f)
                {
                    beforeScorch = heights[i];
                    var cover = ScorchRelief.Apply(worldX, worldZ, scorch, ref heights[i], ref bed[i], ref waterLevel[i],
                        ref lavaPool[i]);
                    if (cover != ScorchSurface.None) (scorchCover ??= new ScorchSurface[count])[i] = cover;
                }

                // An anomaly's sinkhole or slot canyon (AnomalyColumns.Cut) on a dry column: the walls inside are bare
                if (anomalies is not null && !waterfall && waterLevel[i] == NoWater
                    && AnomalyColumns.Cut(anomalies, worldX, worldZ, ref heights[i]) == 2)
                    soil = 0;

                dirtDepth[i] = (byte)soil;

                // The funky terrain's strength here, folded into the column after the loop (FunkyTerrain.Build)
                var funk = FunkyTerrain.Weight(worldX, worldZ, heights[i], biome, oceanWeight, desertWeight,
                    surfaceWater, waterLevel[i]);
                if (funk > 0f) funk *= ExtremeRanges.FunkShare(worldX, worldZ) * RockTowers.FunkShare(worldX, worldZ)
                                         * WildMassifs.FunkShare(worldX, worldZ) * JungleRivers.ReliefKept(worldX, worldZ)
                                         * AlpineRegions.FunkShare(worldX, worldZ);
                // The craggy ranges and the foot shelves keep their own shape
                if (crag.Exists) funk *= 1f - crag.Fade;
                if (onShelf) funk = 0f;
                if (funk > 0f && !waterfall) (funkWeight ??= new float[count])[i] = funk;

                // An earth pillar (Uplands) raises the column into its spire, which the funk never reshapes; the
                // identity off every pillar
                if (earthPillars && EarthPillars.Raise((int)worldX, (int)worldZ, ref heights[i], ref bed[i], ref soil))
                {
                    dirtDepth[i] = (byte)soil;
                    if (funkWeight is not null) funkWeight[i] = 0f;
                }

                // A desert pyramid raises its stepped mass and the dune bank on its buried side, pins its porch and trims
                // the approach in front (the stamp lays the bricks into the raised rows); no cave mouth opens on it
                var raisedBy = 0;
                var onPyramid = pyramids && PyramidPlacement.Shape((int)worldX, (int)worldZ, ref heights[i], out raisedBy);
                if (onPyramid)
                {
                    soil = Math.Min(Math.Max(soil, 1) + raisedBy, byte.MaxValue);
                    dirtDepth[i] = (byte)soil;
                    bed[i] = Math.Max(bed[i], heights[i]);
                    if (funkWeight is not null) funkWeight[i] = 0f;
                }

                // A jungle shrine stands on ground eased to its level, which no cave mouth or funky form breaks
                var onShrine = shrines && JungleShrinePlacement.Shape((int)worldX, (int)worldZ, ref heights[i]);
                if (onShrine)
                {
                    bed[i] = heights[i];
                    if (funkWeight is not null) funkWeight[i] = 0f;
                }

                // The sea cliff coast's strength here, for its carver (SeaCliffColumns.Build after the loop)
                var seaCliff = SeaCliffs.Region(worldX, worldZ, oceanWeight);
                if (seaCliff > 0f)
                {
                    (cliffStrength ??= new float[count])[i] = seaCliff;
                    (cliffOcean ??= new float[count])[i] = oceanWeight;
                }

                // Surface cave entrances fade out before the shore band too: an entrance on a beach
                // let a cave breach the sand into a water-filled hole (see the ravine fade above).
                var entranceShore = 1f - MathUtils.SmoothStep(
                    WorldGenerationConfig.OceanShoreWeight - WorldGenerationConfig.EntranceShoreFade,
                    WorldGenerationConfig.OceanShoreWeight, oceanWeight);
                entrance[i] = MostEntranceWeight(worldX, worldZ) * entranceShore;
                // No cave mouth opens under a scorched lava floor (it would drain it)
                if (scorch > 0f && lavaPool[i]) entrance[i] = 0f;
                // Nor under an oasis's lush ground, where it would drain the pond or pit the green ring
                entrance[i] *= 1f - oasisLush;
                if (onPyramid || onShrine) entrance[i] = 0f;
                // Nor in a hot spring's, an oil pool's or a salt flat's footprint, where it would drain the bowl or pit the pan
                if (poolGuard) entrance[i] = 0f;
                // Nor on a wide beach
                entrance[i] *= 1f - beachShare;
                // Nor on the mud shores and banks of the jungle's river country
                if (JungleRivers.GroundAt(worldX, worldZ, heights[i], riverLevel, riverReach) is not RiverGround.None and var shoreGround)
                {
                    (riverGround ??= new RiverGround[count])[i] = shoreGround;
                    entrance[i] = 0f;
                }
                // Nor through a craggy range's path or the lip over a hollow
                if (crag.OnLedge || crag.Hollow || crag.Surface == CraggySurface.Turf) entrance[i] = 0f;
                ranges.Add(i, crag, waterfall);

                intensity[i] = TerrainNoise.IntensityNoise.GetNoise(worldX, worldZ) * WorldGenerationConfig.CaveIntensityRange;
                biomes[i] = LakeHeads.FloraBiome(worldX, worldZ,
                    BiomeClassifier.DitherBiome(worldX, worldZ, biome, oceanWeight, desertWeight));
                // Ground left standing over a wide beach is the land behind it, not sand
                if (biomes[i] == Biome.Beach && heights[i] > WorldGenerationConfig.SeaLevel + BeachConfig.SandTop)
                    biomes[i] = CoastShores.LandBiomeAt(worldX, worldZ);
            }
        }

        if (!whole)
        {
            // A waterfall keeps the scorched shapes and the funky terrain off its columns
            var reshaped = funkWeight is not null && funkWeight[0] > 0f;
            var lowest = Math.Min(heights[0], beforeScorch);
            if (reshaped) lowest = Math.Min(lowest, FunkyTerrain.LowestOf(heights[0], funkWeight![0]));
            ground = new PointGround(heights[0], reshaped, lowest);
            return null;
        }

        // The biome-tint lattice climate of this column's minimum corner, evaluated once here so
        // the chunk mesher reads it instead of noise. The int arguments convert to float exactly
        // as BiomeTint.TintsAt(chunkX << LatticeShift, ...) receives them on the direct path (the
        // far LOD, the felled tree), so both paths see the same bits; do not reuse baseX/baseZ.
        TintClimate(chunkX << Chunk.SizeShift, chunkZ << Chunk.SizeShift, out var cornerWarmth, out var cornerWetness);
        // And the sky grass's tint at the same corner, with the same int-to-float arguments
        var cornerSkyFrost = SkyBiomeField.FrostWeight(chunkX << Chunk.SizeShift, chunkZ << Chunk.SizeShift);

        // Raises each funky column's height to its real top, before ColumnData takes the min and max
        var funky = funkWeight is null ? null : FunkyTerrain.Build(chunkX, chunkZ, heights, funkWeight);
        // The funky spires fold their sculpted forms into the same bands (and raise those columns too)
        if (waterfalls) funky = SpireColumns.Apply(chunkX, chunkZ, heights, bed, waterLevel, funky);
        // And the mega arches their pillars and roofs, over land or standing in the water
        if (waterfalls) funky = MegaArchColumns.Apply(chunkX, chunkZ, heights, funky);
        // And the rock monoliths; their verdicts keep clear of the waterfalls, whose verdicts measure the probe columns
        // (waterfalls false), which skip this step and so cannot recurse
        if (waterfalls) funky = MonolithColumns.Apply(chunkX, chunkZ, heights, funky);
        // And the scorchlands' shards, slabs and floating rocks
        funky = ScorchColumns.Apply(chunkX, chunkZ, heights, bed, waterLevel, funky);
        // And the worldgen anomalies' islands, ledges, pillars, needles, bridges, mushroom rocks and hollow hills
        funky = AnomalyColumns.Apply(chunkX, chunkZ, anomalies, heights, funky);
        // And the desert rock formations' buttes, arches, wave rock and cave rocks; their verdicts keep clear of the
        // waterfalls, whose verdicts measure the probe columns (waterfalls false), which skip this step
        if (waterfalls) funky = DesertRockColumns.Apply(chunkX, chunkZ, heights, funky);
        // And the karst islets standing in the sea and the wide lakes; their verdicts keep clear of the spires and arches,
        // whose verdicts measure the probe columns (waterfalls false), which skip this step and so cannot recurse
        if (waterfalls)
            funky = KarstIsletColumns.Apply(chunkX, chunkZ, heights, bed, waterLevel, dirtDepth, biomes, funky);
        // And the giant leaning rocks, which keep clear of all of those; the probe columns skip them for the same reason
        if (waterfalls) funky = LeaningRockColumns.Apply(chunkX, chunkZ, heights, funky);
        // And the dry towers with their scree slopes, which keep clear of every form before and after them
        DryTowerCells? dryTowers = null;
        if (waterfalls) funky = DryTowerColumns.Apply(chunkX, chunkZ, heights, bed, waterLevel, entrance, funky, out dryTowers);
        // And the craggy ranges' hollows, after every pass that cleans or folds into the bands: they only take rock out from
        // under heights the height term already gave
        funky = CraggyHollows.Apply(chunkX, chunkZ, ranges.Hollowed, heights, funky);
        // And the cliff prows, over the walls and hollows they grow from; their verdicts ask the waterfalls', which measure
        // the probe columns (waterfalls false)
        if (waterfalls) funky = CliffProwColumns.Apply(chunkX, chunkZ, ranges, heights, bed, waterLevel, biomes, funky);
        // Last, the desert sinkholes drop the columns they open to the sky, so the sun lights their shafts; their
        // verdicts measure the probe columns (waterfalls false), which skip this step and so cannot recurse
        if (waterfalls) DesertSinkholes.LowerColumns(chunkX, chunkZ, heights);
        // And the desert hollows, basins and clefts of bare rock in the red desert, clear of all of those
        if (waterfalls) funky = DesertHollowColumns.Apply(chunkX, chunkZ, heights, entrance, funky);
        // And the mountain passages, whose verdicts measure the land and never a computed column
        PassageCells? passages = null;
        if (waterfalls) funky = PassageColumns.Apply(chunkX, chunkZ, heights, entrance, funky, out passages);

        var seaCliffs = WorldSeed.Profile == WorldGenProfile.Dynamic
            ? SeaCliffColumns.Build(chunkX, chunkZ, cliffStrength, cliffOcean) : null;

        return new ColumnData(heights, dirtDepth, entrance, intensity, biomes, bed, waterLevel,
            cornerWarmth, cornerWetness, oasis, lavaPool, land, funky, shore, seaCliffs, scorchCover, cornerSkyFrost,
            oilPool, ranges.OnRange)
        {
            Trails = ranges.Trails, Alpine = ranges.Alpine, RiverGround = riverGround, Passages = passages, DryTowers = dryTowers,
        };
    }

    /// <summary>
    /// How many blocks a ravine lowers the terrain at (x, z): a ridged noise band (|n| close to
    /// zero) gives the canyon line, a rarity mask makes ravines finite segments and fades their
    /// ends out, and the parabolic profile gives steep walls with a rounded floor.
    /// </summary>
    internal static int RavineDepthAt(float x, float z)
    {
        var mask = MathUtils.SmoothStep(
            WorldGenerationConfig.RavineMaskStart,
            WorldGenerationConfig.RavineMaskEnd,
            TerrainNoise.RavineMask.GetNoise(x, z));
        if (mask <= 0f) return 0;

        var warpedX = x;
        var warpedZ = z;
        TerrainNoise.RavineWarp.DomainWarp(ref warpedX, ref warpedZ);

        var ridge = MathF.Abs(TerrainNoise.RavineRidge.GetNoise(warpedX, warpedZ));
        if (ridge >= WorldGenerationConfig.RavineWidth) return 0;

        var t = ridge / WorldGenerationConfig.RavineWidth;
        return (int)(WorldGenerationConfig.RavineDepth * mask * (1f - t * t));
    }

    /// <summary>
    /// 0..1 share of a ravine's cut that survives at a column. A ravine is a land feature, and one
    /// running into water used to leave a dry trench slicing the water's edge, because the flood
    /// only reaches columns whose own bed already sits below the level: full cut on dry land, gone
    /// under the ocean (<see cref="WorldGenerationConfig.OceanShoreWeight"/>) and gone across any
    /// lake's or river's footprint (<see cref="WorldGenerationConfig.WaterBodyThreshold"/>), so a
    /// body's bank is never carved out from under its own surface. A column only holds a surface
    /// water level above that threshold, so the second fade leaves every lake and river uncut by
    /// construction while the ocean keeps its own gashes as trenches. Compute raises the
    /// surface-water weight to a great lake's ravine guard times that threshold, so the cut is
    /// already gone at a great lake's outline and tapers back in across its guard band, leaving
    /// its banks and island whole.
    /// </summary>
    /// <summary>
    /// How deep the ravines and canyons cut the dry land column (x, z), as <see cref="Compute(int, int, bool)"/> cuts it
    /// from the column's land height (<see cref="LandHeightAt"/>): 0 off every cut. What a feature measured on the land
    /// height (an anomaly's form) reads to keep its foot off a gorge it would otherwise hang over.
    /// </summary>
    internal static int CutDepthAt(float x, float z) => CutDepthAt(x, z, out _);

    /// <summary><see cref="CutDepthAt(float, float)"/>, with the frozen plains' cracks' share of the cut on its own.</summary>
    internal static int CutDepthAt(float x, float z, out int crack)
    {
        var land = LandHeightCore(x, z, massifs: true, lonePeaks: true, knolls: true, valley: true,
            out _, out var oceanWeight, out _, out _, out _, out _, out _, out var crackShare, out var crag, out var beachShare);
        var fade = RavineCutFade(oceanWeight, MathF.Max(SurfaceWaterWeight(x, z),
            MathF.Max(crag.Fade, beachShare) * WorldGenerationConfig.WaterBodyThreshold));
        var ravine = WorldGenerationConfig.RavinesEnabled ? (int)(RavineDepthAt(x, z) * fade) : 0;
        var canyon = WorldSeed.Profile == WorldGenProfile.Dynamic
            ? TerrainCanyons.CutDepth((int)x, (int)z, (int)land - ravine, NoWater, oceanWeight, fade)
            : 0;
        var waterLevel = WaterBodies.WaterLevelAt(x, z);
        crack = FrostCrackDepth(x, z, crackShare, fade, waterLevel, null);
        var cut = ravine + canyon + crack;
        return waterLevel == NoWater ? ShoreCut(x, z, (int)land, cut) : cut;
    }

    /// <summary>
    /// A dry column's cut (ravine, canyon and crack together), capped so it never leaves the column under the sea level
    /// beside a sea column (Dynamic; Legacy keeps the cut): the shore fade makes the cut shallow toward the coast, and
    /// this keeps the last columns, whose own ocean weight stands just short of the line, from opening a dry trench
    /// against the sea's water. Asks the four neighbors only of a cut reaching under the sea level, which few hold.
    /// </summary>
    private static int ShoreCut(float x, float z, int height, int cut)
    {
        var floor = WorldGenerationConfig.SeaLevel;
        if (cut <= 0 || height - cut >= floor || WorldSeed.Profile != WorldGenProfile.Dynamic) return cut;
        if (!SeaReach.IsSea(x + 1f, z) && !SeaReach.IsSea(x - 1f, z) && !SeaReach.IsSea(x, z + 1f)
            && !SeaReach.IsSea(x, z - 1f)) return cut;
        return Math.Max(0, height - floor);
    }

    /// <summary>How deep the frozen plains' cracks (<see cref="FrostCracks"/>) cut the column: 0 on a column that holds
    /// water or stands within the cracks' water clearance of any (<see cref="FrostCracks.ClearOfWater"/>, sampled through
    /// <paramref name="memo"/> when the caller has one).</summary>
    private static int FrostCrackDepth(float x, float z, float crackShare, float fade, int waterLevel, CrackWaterMemo? memo)
    {
        if (crackShare <= 0f || waterLevel != NoWater) return 0;
        var depth = FrostCracks.CutDepth(x, z, crackShare, fade);
        return depth > 0 && FrostCracks.ClearOfWater((int)MathF.Floor(x), (int)MathF.Floor(z), memo) ? depth : 0;
    }

    private static float RavineCutFade(float oceanWeight, float surfaceWaterWeight) =>
        (1f - (WorldSeed.Profile == WorldGenProfile.Dynamic
            // Dynamic: gone by the ocean line, so the cut never ends in a dry trench against the sea (ShoreCut takes
            // the last columns); Legacy keeps the cut through the shore band
            ? MathUtils.SmoothStep(WorldGenerationConfig.OceanShoreWeight - WorldGenerationConfig.RavineShoreFade,
                WorldGenerationConfig.OceanShoreWeight, oceanWeight)
            : MathUtils.SmoothStep(WorldGenerationConfig.OceanShoreWeight, 0.5f, oceanWeight)))
        * (1f - MathUtils.SmoothStep(0f, WorldGenerationConfig.WaterBodyThreshold,
            surfaceWaterWeight));
}
