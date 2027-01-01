namespace VoxelEngine.WorldGen;

/// <summary>
/// Every noise channel of the 2D terrain half, read by <see cref="TerrainGenerator"/>, <see cref="BiomeClassifier"/> and <see cref="WaterBodies"/>. Each channel's seed is
/// <see cref="WorldGenerationConfig.Seed"/> plus a fixed per-channel offset. The channels are built by <see cref="Reseed"/>,
/// once by the static constructor and again only by <see cref="WorldSeed.Apply"/> while no worker runs, and are only read
/// otherwise, which keeps every reader safe to call from any worker thread.
/// </summary>
internal static class TerrainNoise
{
    private const int DynamicAbyssSeedOffset = 200;
    private const int VolcanicProvinceSeedOffset = 199;
    private const int DynamicEcotoneSeedOffset = 204;
    private const int CordilleraSeedOffset = 190;
    private const int CordilleraWarpSeedOffset = 191;
    private const int ValleyFlatSeedOffset = 192;
    private const int CanyonRidgeSeedOffset = 193;
    private const int CanyonWarpSeedOffset = 194;
    private const int CanyonMaskSeedOffset = 195;
    private const int ShelfSeedOffset = 196;
    private const int StrataSeedOffset = 197;
    private const int ErgSeedOffset = 198;
    private const int ErgRidgeSeedOffset = 201;
    private const int OceanHillSeedOffset = 205;
    private const int OceanRidgeSeedOffset = 206;
    private const int OceanRidgeWarpSeedOffset = 207;
    private const int OceanRidgeMaskSeedOffset = 208;
    private const int OceanSeamountWarpSeedOffset = 209;
    private const int OceanDetailSeedOffset = 210;
    private const int TablelandSeedOffset = 230;
    private const int BigRiverMaskSeedOffset = 311;
    // The irregular rivers and winding lakes (Water/RiverShape, Water/WindingLakes) take 571-578
    private const int RiverShapeSeedOffset = 571;
    // The grand lakes and the shore forms (Water/Grand, Water/Shores) take 871-876
    private const int GrandLakeSeedOffset = 871;
    private const int CoastWarpSeedOffset = 240;
    internal static FastNoiseLite ForestSwellNoise;
    internal static FastNoiseLite HillNoise;
    internal static FastNoiseLite HillMaskNoise;
    internal static FastNoiseLite ValleyRoughNoise;
    internal static FastNoiseLite HillWarp;
    internal static FastNoiseLite DirtNoise;
    internal static FastNoiseLite RavineRidge;
    internal static FastNoiseLite RavineWarp;
    internal static FastNoiseLite RavineMask;
    internal static FastNoiseLite EntranceNoise;
    internal static FastNoiseLite IntensityNoise;
    internal static FastNoiseLite GravelNoise;
    internal static FastNoiseLite ContinentNoise;

    /// <summary>The coast warp of the continent sample (<see cref="BiomeClassifier.ContinentAt"/>
    /// is its one reader); null in a Legacy world or with <see cref="WorldGenerationConfig.CoastWarpEnabled"/> off.</summary>
    internal static FastNoiseLite? CoastWarp;
    internal static FastNoiseLite TemperatureNoise;
    internal static FastNoiseLite HumidityNoise;
    internal static FastNoiseLite ClimateWarp;
    internal static FastNoiseLite DuneNoise;
    internal static FastNoiseLite TrenchMask;
    internal static FastNoiseLite TrenchRidge;
    internal static FastNoiseLite TrenchWarp;
    internal static FastNoiseLite RiverMask;
    internal static FastNoiseLite RiverRidge;
    internal static FastNoiseLite RiverWarp;
    /// <summary>The big-river stretches' mask (<see cref="Water.BigRivers"/>), Dynamic only.</summary>
    internal static FastNoiseLite BigRiverMask;
    /// <summary>A river's width and pool depth along its course, its second meander warp and that warp's strength mask,
    /// and its braid islands (<see cref="Water.RiverShape"/>), Dynamic only.</summary>
    internal static FastNoiseLite RiverWidthNoise;
    internal static FastNoiseLite RiverPoolNoise;
    internal static FastNoiseLite RiverMeanderWarp;
    internal static FastNoiseLite RiverMeanderMask;
    internal static FastNoiseLite RiverBraidNoise;
    /// <summary>A winding lake's width along its reach, its bays and its islets (<see cref="Water.WindingLakes"/>).</summary>
    internal static FastNoiseLite WindingLakeWidthNoise;
    internal static FastNoiseLite WindingLakeBayNoise;
    internal static FastNoiseLite WindingLakeIsletNoise;
    /// <summary>The ragged edge of every shore form and grand lake (<see cref="Water.Shores.ShoreForms"/>).</summary>
    internal static FastNoiseLite ShoreRaggedNoise;
    /// <summary>A grand lake's width along its line, its shore meadows, the stretches and ridges of its valley's sides and
    /// its beaches (<see cref="Water.Grand.GrandLakes"/>).</summary>
    internal static FastNoiseLite GrandLakeWidthNoise;
    internal static FastNoiseLite GrandLakeMeadowNoise;
    internal static FastNoiseLite GrandLakeWallNoise;
    internal static FastNoiseLite GrandLakeRidgeNoise;
    internal static FastNoiseLite GrandLakeBeachNoise;
    internal static FastNoiseLite MountainMask;
    internal static FastNoiseLite MountainNoise;
    internal static FastNoiseLite MountainWarp;
    internal static FastNoiseLite OpennessNoise;
    internal static FastNoiseLite BiomeDitherNoise;
    internal static FastNoiseLite EcotoneNoise;
    internal static FastNoiseLite AbyssNoise;
    internal static FastNoiseLite OceanHillNoise;
    internal static FastNoiseLite OceanRidgeNoise;
    internal static FastNoiseLite OceanRidgeWarp;
    internal static FastNoiseLite OceanRidgeMask;
    internal static FastNoiseLite OceanSeamountWarp;
    internal static FastNoiseLite OceanDetailNoise;
    internal static FastNoiseLite CordilleraNoise;
    internal static FastNoiseLite CordilleraWarp;
    internal static FastNoiseLite ValleyFlatNoise;
    internal static FastNoiseLite CanyonRidgeNoise;
    internal static FastNoiseLite CanyonWarp;
    internal static FastNoiseLite CanyonMaskNoise;
    internal static FastNoiseLite ShelfNoise;
    internal static FastNoiseLite TablelandNoise;
    internal static FastNoiseLite StrataNoise;
    internal static FastNoiseLite ErgNoise;
    internal static FastNoiseLite ErgRidgeNoise;
    /// <summary>The Dynamic desert's life field (DesertZones): dead sand seas against lively stretches.</summary>
    internal static FastNoiseLite DesertLifeNoise;
    internal static FastNoiseLite VolcanicProvinceNoise;
    internal static FastNoiseLite LakeShapeNoise;

    /// <summary>The pack-ice floe field, read only by <see cref="Features.SnowGenerator.IsFrozenWater"/>.</summary>
    internal static FastNoiseLite PackIceNoise;

    /// <summary>The continent-scale relief field behind <see cref="TerrainRelief.HighlandWeight"/>.</summary>
    internal static FastNoiseLite ReliefNoise;

    /// <summary>The low-frequency spine a mountain range's ridges ride (<see cref="TerrainRelief.CellShape"/>).</summary>
    internal static FastNoiseLite MountainSpineNoise;

    /// <summary>Jitters only the range-cell lookup (<see cref="TerrainRelief.RangeLattice"/>), so the
    /// cell borders wander instead of running straight north-south and east-west.</summary>
    internal static FastNoiseLite MountainRangeCellWarp;

    /// <summary>Pulls a massif's outline inward (<see cref="TerrainPeaks.MassifHeight(float, float)"/>),
    /// so its foot is ragged rather than a circle.</summary>
    internal static FastNoiseLite MassifShapeNoise;

    /// <summary>The ridged spur field on a massif's flanks (<see cref="TerrainPeaks.MassifHeight(float, float)"/>).</summary>
    internal static FastNoiseLite MassifSpurNoise;

    /// <summary>Pulls a lone peak's outline inward (<see cref="TerrainPeaks.LonePeakHeight(float, float)"/>),
    /// so its foot is ragged rather than a circle.</summary>
    internal static FastNoiseLite PeakShapeNoise;

    /// <summary>The large-island channel of <see cref="TerrainIslands.LandWeight(float, float, float)"/>.</summary>
    internal static FastNoiseLite IslandNoise;

    /// <summary>The small-island channel of <see cref="TerrainIslands.LandWeight(float, float, float)"/>,
    /// whose threshold an archipelago lowers.</summary>
    internal static FastNoiseLite IslandSmallNoise;

    /// <summary>Pulls a great lake lobe's outline inward (GreatLakes.Sample), so its shore has bays.</summary>
    internal static FastNoiseLite GreatLakeShapeNoise;

    static TerrainNoise()
    {
        Reseed();
    }

    /// <summary>
    /// Builds every noise channel from the current <see cref="WorldGenerationConfig.Seed"/>. The
    /// static constructor runs it once; <see cref="WorldSeed.Apply"/> runs it again between worlds,
    /// only while no worker thread can read these fields.
    /// </summary>
    internal static void Reseed()
    {
        // The rolling base keeps the original seed and settings exactly, so natural terrain
        // is unchanged wherever the flat mask stays at zero. The mask is rare and
        // low-frequency on purpose: most of the world keeps its old look, and only large
        // patches go flat, with a wide soft blend between.
        ForestSwellNoise = MakeNoise(52, WorldGenerationConfig.ForestSwellFrequency, octaves: 2);
        HillNoise = MakeNoise(54, WorldGenerationConfig.HillFrequency, octaves: 3);
        HillMaskNoise = MakeNoise(55, WorldGenerationConfig.HillMaskFrequency, octaves: 2);
        ValleyRoughNoise = MakeNoise(56, WorldGenerationConfig.ValleyRoughFrequency);

        // Winding hill outlines, the same domain-warp trick the ravines and rivers use
        HillWarp = MakeWarp(57, WorldGenerationConfig.HillWarpFrequency, WorldGenerationConfig.HillWarpAmplitude);

        DirtNoise = MakeNoise(11, WorldGenerationConfig.DirtDepthFrequency);
        RavineRidge = MakeNoise(21, WorldGenerationConfig.RavineRidgeFrequency);
        RavineMask = MakeNoise(23, WorldGenerationConfig.RavineMaskFrequency);
        EntranceNoise = MakeNoise(31, WorldGenerationConfig.EntranceFrequency);
        IntensityNoise = MakeNoise(41, WorldGenerationConfig.CaveIntensityFrequency);
        GravelNoise = MakeNoise(61, WorldGenerationConfig.GravelFrequency);
        var dynamic = WorldSeed.Profile == WorldGenProfile.Dynamic;
        ContinentNoise = MakeNoise(70, dynamic ? WorldGenerationConfig.DynamicContinentFrequency
            : WorldGenerationConfig.ContinentFrequency, octaves: 2);
        // Offset 240 was unused (the hell halls took 224); Legacy keeps its unwarped coasts.
        CoastWarp = dynamic && WorldGenerationConfig.CoastWarpEnabled
            ? MakeWarp(CoastWarpSeedOffset, WorldGenerationConfig.CoastWarpFrequency, WorldGenerationConfig.CoastWarpAmplitude,
                WorldGenerationConfig.CoastWarpOctaves)
            : null;
        // Temperature is a single octave on purpose: the fine octave only steepened the gradient,
        // which is what squeezes the temperate band between snow and sand. Single-octave output
        // spans the raw [-1, 1] where two-octave FBm was scaled by 1/1.5, so this choice also set
        // the cold ramp's share (taiga, frozen, snow) and re-laid every temperature value.
        TemperatureNoise = MakeNoise(71, dynamic ? WorldGenerationConfig.DynamicTemperatureFrequency
            : WorldGenerationConfig.TemperatureFrequency);
        HumidityNoise = MakeNoise(88, dynamic ? WorldGenerationConfig.DynamicHumidityFrequency
            : WorldGenerationConfig.HumidityFrequency, octaves: 2);
        // One displacement shared by both climate channels, so a border bends the same way in
        // temperature and humidity and the tint follows. Offset 151 is unused: this class uses at
        // most 90, the feature generators and caves at most 142.
        ClimateWarp = MakeWarp(151, WorldGenerationConfig.ClimateWarpFrequency, WorldGenerationConfig.ClimateWarpAmplitude);
        DuneNoise = MakeNoise(72, WorldGenerationConfig.DuneFrequency, octaves: 3);
        TrenchMask = MakeNoise(73, WorldGenerationConfig.TrenchMaskFrequency);
        TrenchRidge = MakeNoise(74, WorldGenerationConfig.TrenchFrequency);

        // Displaces the ridge lookup so ravines wind instead of following straight noise contours
        RavineWarp = MakeWarp(22, WorldGenerationConfig.RavineWarpFrequency, WorldGenerationConfig.RavineWarpAmplitude);

        // Trench lines wind the same way, so a gash runs along the basin floor instead of
        // tracking a straight noise contour
        TrenchWarp = MakeWarp(75, WorldGenerationConfig.TrenchWarpFrequency, WorldGenerationConfig.TrenchWarpAmplitude);

        RiverMask = MakeNoise(81, WorldGenerationConfig.RiverMaskFrequency);
        RiverRidge = MakeNoise(82, WorldGenerationConfig.RiverFrequency);

        // Like the trench, a river winds rather than tracking a straight noise contour
        RiverWarp = MakeWarp(83, WorldGenerationConfig.RiverWarpFrequency, WorldGenerationConfig.RiverWarpAmplitude);
        BigRiverMask = MakeNoise(BigRiverMaskSeedOffset, BigWaterConfig.BigRiverMaskFrequency);
        RiverWidthNoise = MakeNoise(RiverShapeSeedOffset, BigWaterConfig.RiverWidthFrequency);
        RiverPoolNoise = MakeNoise(RiverShapeSeedOffset + 1, BigWaterConfig.RiverPoolFrequency);
        RiverMeanderWarp = MakeWarp(RiverShapeSeedOffset + 2, BigWaterConfig.RiverMeanderFrequency,
            BigWaterConfig.RiverMeanderAmplitude);
        RiverMeanderMask = MakeNoise(RiverShapeSeedOffset + 3, BigWaterConfig.RiverMeanderMaskFrequency);
        RiverBraidNoise = MakeNoise(RiverShapeSeedOffset + 4, BigWaterConfig.BraidFrequency);
        WindingLakeWidthNoise = MakeNoise(RiverShapeSeedOffset + 5, BigWaterConfig.WindingLakeWidthFrequency);
        WindingLakeBayNoise = MakeNoise(RiverShapeSeedOffset + 6, BigWaterConfig.WindingLakeBayFrequency, octaves: 2);
        WindingLakeIsletNoise = MakeNoise(RiverShapeSeedOffset + 7, BigWaterConfig.WindingLakeIsletFrequency);
        ShoreRaggedNoise = MakeNoise(GrandLakeSeedOffset, GrandLakeConfig.RaggedFrequency, octaves: 2);
        GrandLakeWidthNoise = MakeNoise(GrandLakeSeedOffset + 1, GrandLakeConfig.WidthFrequency);
        GrandLakeMeadowNoise = MakeNoise(GrandLakeSeedOffset + 2, GrandLakeConfig.MeadowFrequency);
        GrandLakeWallNoise = MakeNoise(GrandLakeSeedOffset + 3, GrandLakeConfig.WallMaskFrequency);
        GrandLakeRidgeNoise = MakeNoise(GrandLakeSeedOffset + 4, GrandLakeConfig.WallRidgeFrequency, octaves: 3);
        GrandLakeBeachNoise = MakeNoise(GrandLakeSeedOffset + 5, GrandLakeConfig.BeachFrequency);

        MountainMask = MakeNoise(84, WorldGenerationConfig.MountainMaskFrequency, octaves: 2);
        MountainNoise = MakeNoise(85, WorldGenerationConfig.MountainFrequency, octaves: 3);
        OpennessNoise = MakeNoise(86, WorldGenerationConfig.OpennessFrequency, octaves: 2);
        BiomeDitherNoise = MakeNoise(89, WorldGenerationConfig.BiomeDitherFrequency);
        // Abyss uses 200; ecotones follow the reserved 190-203 future channels.
        AbyssNoise = MakeNoise(DynamicAbyssSeedOffset, WorldGenerationConfig.DynamicAbyssFrequency);
        EcotoneNoise = MakeNoise(DynamicEcotoneSeedOffset, WorldGenerationConfig.DynamicEcotoneFrequency);
        // The deep-ocean relief (OceanRelief) takes 205-210
        OceanHillNoise = MakeNoise(OceanHillSeedOffset, WorldFeatureConfig.OceanHillFrequency, octaves: 2);
        OceanRidgeNoise = MakeNoise(OceanRidgeSeedOffset, WorldFeatureConfig.OceanRidgeFrequency);
        OceanRidgeWarp = MakeWarp(OceanRidgeWarpSeedOffset, WorldFeatureConfig.OceanRidgeWarpFrequency,
            WorldFeatureConfig.OceanRidgeWarpAmplitude);
        OceanRidgeMask = MakeNoise(OceanRidgeMaskSeedOffset, WorldFeatureConfig.OceanRidgeMaskFrequency);
        OceanSeamountWarp = MakeWarp(OceanSeamountWarpSeedOffset, WorldFeatureConfig.OceanSeamountWarpFrequency,
            WorldFeatureConfig.OceanSeamountWarpAmplitude);
        OceanDetailNoise = MakeNoise(OceanDetailSeedOffset, WorldFeatureConfig.OceanDetailFrequency, octaves: 2);
        CordilleraNoise = MakeNoise(CordilleraSeedOffset, WorldGenerationConfig.CordilleraFrequency);
        CordilleraWarp = MakeWarp(CordilleraWarpSeedOffset, WorldGenerationConfig.CordilleraWarpFrequency,
            WorldGenerationConfig.CordilleraWarpAmplitude);
        ValleyFlatNoise = MakeNoise(ValleyFlatSeedOffset, WorldGenerationConfig.ValleyFlatFrequency);
        CanyonRidgeNoise = MakeNoise(CanyonRidgeSeedOffset, WorldGenerationConfig.CanyonFrequency);
        CanyonWarp = MakeWarp(CanyonWarpSeedOffset, WorldGenerationConfig.CanyonWarpFrequency,
            WorldGenerationConfig.CanyonWarpAmplitude);
        CanyonMaskNoise = MakeNoise(CanyonMaskSeedOffset, WorldGenerationConfig.CanyonMaskFrequency);
        ShelfNoise = MakeNoise(ShelfSeedOffset, WorldGenerationConfig.ShelfFrequency);
        TablelandNoise = MakeNoise(TablelandSeedOffset, WorldGenerationConfig.TablelandFrequency);
        StrataNoise = MakeNoise(StrataSeedOffset, WorldGenerationConfig.StrataFrequency);
        ErgNoise = MakeNoise(ErgSeedOffset, WorldGenerationConfig.ErgFrequency);
        ErgRidgeNoise = MakeNoise(ErgRidgeSeedOffset, WorldGenerationConfig.ErgRidgeFrequency);
        DesertLifeNoise = MakeNoise(DesertConfig.LifeSeedOffset, DesertConfig.LifeFrequency, DesertConfig.LifeOctaves);
        VolcanicProvinceNoise = MakeNoise(VolcanicProvinceSeedOffset,
            WorldGenerationConfig.VolcanicProvinceFrequency);
        LakeShapeNoise = MakeNoise(90, WorldGenerationConfig.LakeShapeFrequency);
        // Offset 152 was unused (ClimateWarp took 151, the feature generators stop at 142)
        PackIceNoise = MakeNoise(152, WorldGenerationConfig.PackIceFrequency, octaves: 2);
        // Offsets 153 and 154 were unused (PackIce took 152)
        ReliefNoise = MakeNoise(153, WorldGenerationConfig.ReliefFrequency, octaves: 2);
        MountainSpineNoise = MakeNoise(154, WorldGenerationConfig.MountainSpineFrequency);
        // Offset 155 was unused too
        MountainRangeCellWarp = MakeWarp(155, WorldGenerationConfig.MountainRangeCellWarpFrequency,
            WorldGenerationConfig.MountainRangeCellWarpAmplitude);
        // Offsets 156, 157 and 158 were unused (phase A stopped at 155)
        MassifShapeNoise = MakeNoise(156, WorldGenerationConfig.MassifShapeFrequency);
        MassifSpurNoise = MakeNoise(157, WorldGenerationConfig.MassifSpurFrequency, octaves: 2);
        PeakShapeNoise = MakeNoise(158, WorldGenerationConfig.PeakShapeFrequency);
        // Offsets 159 and 160 were unused (phase B stopped at 158)
        IslandNoise = MakeNoise(159, WorldGenerationConfig.IslandLargeFrequency, octaves: 2);
        IslandSmallNoise = MakeNoise(160, WorldGenerationConfig.IslandSmallFrequency, octaves: 2);
        // Offset 161 was the next free one (phase C stopped at 160)
        GreatLakeShapeNoise = MakeNoise(161, WorldGenerationConfig.GreatLakeShapeFrequency, octaves: 2);

        // Mountains wind like ravines and rivers, so a range snakes instead of tracking a contour
        MountainWarp = MakeWarp(87, WorldGenerationConfig.MountainWarpFrequency, WorldGenerationConfig.MountainWarpAmplitude);
    }

    /// <summary>An OpenSimplex2 domain warp seeded from the world seed plus <paramref name="seedOffset"/>;
    /// more than one octave warps progressively (each octave displaces the point the next one reads).</summary>
    internal static FastNoiseLite MakeWarp(int seedOffset, float frequency, float amplitude, int octaves = 1)
    {
        var warp = new FastNoiseLite(WorldGenerationConfig.Seed + seedOffset);
        warp.SetDomainWarpType(FastNoiseLite.DomainWarpType.OpenSimplex2);
        warp.SetFrequency(frequency);
        warp.SetDomainWarpAmp(amplitude);
        if (octaves <= 1) return warp;
        warp.SetFractalType(FastNoiseLite.FractalType.DomainWarpProgressive);
        warp.SetFractalOctaves(octaves);
        return warp;
    }

    /// <summary>OpenSimplex2 noise seeded from the world seed; more than one octave turns on FBm.</summary>
    internal static FastNoiseLite MakeNoise(int seedOffset, float frequency, int octaves = 1) =>
        OpenSimplex2Batch.CreateScalar(WorldGenerationConfig.Seed + seedOffset, frequency, octaves);

    /// <summary><see cref="MakeNoise"/> with its AVX2 twin, for a stamp that samples a whole lattice at once.</summary>
    internal static OpenSimplex2Batch MakeBatchNoise(int seedOffset, float frequency, int octaves = 1) =>
        new(WorldGenerationConfig.Seed + seedOffset, frequency, octaves);
}
