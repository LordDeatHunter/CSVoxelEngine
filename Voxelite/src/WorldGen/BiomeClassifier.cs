using System;
using VoxelEngine.WorldGen.Coast;
using VoxelEngine.WorldGen.Wetlands;

namespace VoxelEngine.WorldGen;

/// <summary>
/// The biome climate split of the 2D terrain half: continentalness, temperature and humidity turned into the smooth ocean,
/// desert and arid weights and the biome they classify to (<see cref="BiomeWeights(float, float, out float, out float, out float)"/>,
/// over the pure <see cref="Classify"/> / <see cref="ColdOf"/> / <see cref="WarmOf"/> / <see cref="DryOf"/> /
/// <see cref="SemiDryOf"/> seams), the cold and warm ramps, and stored surface ecotones (<see cref="DitherBiome"/>).
/// <see cref="SampleClimate"/> is the one reader of the temperature and humidity noises, which it reads at a domain-warped
/// position, so every consumer (the biome, the cold and warm weights, the tint climate) sees the same values. A pure function of (x, z) and the seed, read on any worker
/// thread; <see cref="TerrainGenerator"/> forwards its public queries here.
/// </summary>
internal static class BiomeClassifier
{
    /// <summary>The raw temperature and humidity noise at the domain-warped position of (x, z): the
    /// only reader of <see cref="TerrainNoise.TemperatureNoise"/>, <see cref="TerrainNoise.HumidityNoise"/>
    /// and <see cref="TerrainNoise.ClimateWarp"/>, so every climate consumer sees the same warped
    /// sample. The warp is exactly zero at the origin, so the origin's raw humidity stays exactly 0.</summary>
    internal static void SampleClimate(float x, float z, out float temperature, out float humidity)
    {
        var wx = x;
        var wz = z;
        TerrainNoise.ClimateWarp.DomainWarp(ref wx, ref wz);
        temperature = TerrainNoise.TemperatureNoise.GetNoise(wx, wz);
        humidity = TerrainNoise.HumidityNoise.GetNoise(wx, wz);
    }

    /// <summary>The ocean and desert weights and the biome they classify to; the arid weight is
    /// discarded (<see cref="BiomeWeights(float, float, out float, out float, out float)"/>).</summary>
    public static Biome BiomeWeights(float x, float z, out float oceanWeight, out float desertWeight) =>
        BiomeWeights(x, z, out oceanWeight, out desertWeight, out _);

    /// <summary>
    /// 0..1 weights of the land profiles <see cref="TerrainGenerator.Compute"/> needs, plus the biome they
    /// classify to. Ocean takes the share of continentalness that falls low; desert takes the
    /// warm+dry share of what is left, so a coastal blend never grows a desert out over the water.
    /// Desert needs firmly warm air (the midpoint of the warm ramp,
    /// <see cref="WorldGenerationConfig.TemperatureWarmStart"/>..<see cref="WorldGenerationConfig.TemperatureWarmEnd"/>)
    /// and the cold biomes firmly cold air (<see cref="WorldGenerationConfig.ColdBiomeMinCold"/> on
    /// the cold ramp), so the raw-noise band between the two ramps is temperate forest or steppe and
    /// dunes never touch snow. <paramref name="desertWeight"/> is min(warm, dry) scaled by the land
    /// share, so it is exactly 0.5 on the inland desert line, on the humid border and the temperate
    /// border alike. <paramref name="aridWeight"/> is the semi-dry weight scaled the same way: 1 on
    /// dry and semi-dry land alike (the ramps are exclusive, so any dryness means fully semi-dry), so
    /// it flattens the steppe, the savanna and the tundra into plains. The cold biomes ride the
    /// forest's height profile, so they need no weight of their own here. Every weight is smooth,
    /// which is what lets <see cref="TerrainGenerator.Compute"/> lerp the height across a border
    /// instead of stepping. <paramref name="oceanWeight"/> is the folded weight: the pre-island ocean
    /// weight (<see cref="PreIslandOceanWeight"/>) times one minus the island land weight
    /// (<see cref="TerrainIslands.LandWeight(float, float, float)"/>), so an island is ordinary land of
    /// its climate to every consumer, while land and the coast band, where the island term is exactly
    /// 0, keep their bits.
    /// </summary>
    public static Biome BiomeWeights(float x, float z, out float oceanWeight, out float desertWeight,
        out float aridWeight) =>
        BiomeWeights(x, z, out oceanWeight, out desertWeight, out aridWeight, out _);

    /// <summary>
    /// <see cref="BiomeWeights(float, float, out float, out float, out float)"/> plus the smooth jungle
    /// weight, <see cref="JungleOf"/> scaled by the land share (exactly 0 outside the hot, soaked corner).
    /// </summary>
    public static Biome BiomeWeights(float x, float z, out float oceanWeight, out float desertWeight,
        out float aridWeight, out float jungleWeight)
    {
        oceanWeight = FoldedOceanWeight(x, z, out _, out _, out _);
        return WeightsForOcean(x, z, oceanWeight, out desertWeight, out aridWeight, out jungleWeight);
    }

    /// <summary>
    /// The ocean weight every consumer reads: the pre-island weight (<paramref name="preOceanWeight"/>)
    /// folded by the island land weight (<paramref name="island"/>) as pre * (1 - island), plus the island's
    /// Dynamic rise budget (<paramref name="islandRise"/>, <see cref="TerrainIslands.LandWeight(float, float, float, float, out float)"/>)
    /// for the land profile. One continent read feeds both the weight and the island's offshore fade.
    /// </summary>
    internal static float FoldedOceanWeight(float x, float z, out float preOceanWeight, out float island,
        out float islandRise) =>
        SeaCliffs.WithHeadlands(x, z, CoastOceanWeight(x, z, out preOceanWeight, out island, out islandRise));

    /// <summary>
    /// <see cref="FoldedOceanWeight"/> before the sea cliffs' headlands are folded in: the island-folded weight, which
    /// the cliff sites read to find the coast without recursing through their own fold.
    /// </summary>
    internal static float CoastOceanWeight(float x, float z, out float preOceanWeight, out float island,
        out float islandRise)
    {
        var continent = ContinentAt(x, z);
        preOceanWeight = OceanWeightOf(continent);
        island = TerrainIslands.LandWeight(x, z, preOceanWeight, continent, out islandRise);
        // No multiply when the island term is 0, so land, the coast band and the spawn keep their bits.
        return IslandFolded(preOceanWeight, island);
    }

    /// <summary>The pre-island ocean weight folded by an island land weight: pre * (1 - island), or pre itself when
    /// the island term is 0, so land, the coast band and the spawn keep their bits.</summary>
    internal static float IslandFolded(float preOceanWeight, float island) =>
        island > 0f ? preOceanWeight * (1f - island) : preOceanWeight;

    /// <summary>The ocean weight before the island fold: the share of continentalness that falls
    /// low.</summary>
    internal static float PreIslandOceanWeight(float x, float z) => OceanWeightOf(ContinentAt(x, z));

    /// <summary>The continent sample at the coast-warped position (<see cref="CoastWarped"/>): the one reader
    /// of <see cref="TerrainNoise.ContinentNoise"/> for the biome weights and the island offshore fade, so every
    /// consumer of the ocean weight sees the same warped coast.</summary>
    internal static float ContinentAt(float x, float z)
    {
        CoastWarped(ref x, ref z);
        return TerrainNoise.ContinentNoise.GetNoise(x, z);
    }

    /// <summary>The pre-island ocean weight of the continent sampled at exactly (x, z), with no coast warp.</summary>
    internal static float UnwarpedOceanWeight(float x, float z) =>
        OceanWeightOf(TerrainNoise.ContinentNoise.GetNoise(x, z));

    /// <summary>The pre-island ocean weight of a continent sample: 1 at or below
    /// <see cref="WorldGenerationConfig.ContinentOceanStart"/>, 0 at or above
    /// <see cref="WorldGenerationConfig.ContinentOceanEnd"/>.</summary>
    private static float OceanWeightOf(float continent)
    {
        // Off, the ocean weight is 0 everywhere: one land profile
        var gate = WorldGenerationConfig.BiomesEnabled ? 1f : 0f;
        return (1f - MathUtils.SmoothStep(WorldGenerationConfig.ContinentOceanStart,
            WorldGenerationConfig.ContinentOceanEnd, continent)) * gate;
    }

    /// <summary>Moves (x, z) to where the continent is sampled: the coast warp
    /// (<see cref="TerrainNoise.CoastWarp"/>), faded to exactly nothing inside the Dynamic spawn
    /// clearing (<see cref="TerrainRelief.DynamicSpawnClear"/>). Leaves (x, z) untouched in a Legacy
    /// world, so its coasts keep their bits. Never read for climate (invariant 8).</summary>
    internal static void CoastWarped(ref float x, ref float z)
    {
        if (TerrainNoise.CoastWarp is not { } warp) return;
        var clear = TerrainRelief.DynamicSpawnClear(x, z);
        if (clear <= 0f) return;
        var wx = x;
        var wz = z;
        warp.DomainWarp(ref wx, ref wz);
        x += (wx - x) * clear;
        z += (wz - z) * clear;
    }

    /// <summary>The desert and arid weights and the biome of (x, z) for a given (already folded)
    /// ocean weight: the climate half of
    /// <see cref="BiomeWeights(float, float, out float, out float, out float)"/>.</summary>
    internal static Biome WeightsForOcean(float x, float z, float oceanWeight, out float desertWeight,
        out float aridWeight) =>
        WeightsForOcean(x, z, oceanWeight, out desertWeight, out aridWeight, out _);

    /// <summary>The climate half with the jungle weight too.</summary>
    internal static Biome WeightsForOcean(float x, float z, float oceanWeight, out float desertWeight,
        out float aridWeight, out float jungleWeight) =>
        WeightsForOcean(x, z, oceanWeight, out desertWeight, out aridWeight, out jungleWeight, out _, out _);

    /// <summary>The climate half with the jungle and the wetland weights (<see cref="Wetland.Weights"/>):
    /// the swamp and mangrove weights the land profile is pulled onto the sea-level marsh by.</summary>
    internal static Biome WeightsForOcean(float x, float z, float oceanWeight, out float desertWeight,
        out float aridWeight, out float jungleWeight, out float swampWeight, out float mangroveWeight) =>
        WeightsForOcean(x, z, oceanWeight, out desertWeight, out aridWeight, out jungleWeight, out swampWeight,
            out mangroveWeight, out _);

    /// <summary>The climate half with the frost weight too (<see cref="FrostOf"/>, the frozen wasteland's own land
    /// shape, <see cref="Frost.FrostTerrain"/>), scaled by the land share like the others.</summary>
    internal static Biome WeightsForOcean(float x, float z, float oceanWeight, out float desertWeight,
        out float aridWeight, out float jungleWeight, out float swampWeight, out float mangroveWeight,
        out float frostWeight) =>
        WeightsForOcean(x, z, oceanWeight, out desertWeight, out aridWeight, out jungleWeight, out swampWeight,
            out mangroveWeight, out frostWeight, out _);

    /// <summary>The climate half with the wide beach's strength too (<see cref="WideBeaches.Strength"/>), which lays the
    /// beach's profile over the land and the shallows (<see cref="WideBeaches.Shape"/>).</summary>
    internal static Biome WeightsForOcean(float x, float z, float oceanWeight, out float desertWeight,
        out float aridWeight, out float jungleWeight, out float swampWeight, out float mangroveWeight,
        out float frostWeight, out float beachStrength)
    {
        var gate = WorldGenerationConfig.BiomesEnabled ? 1f : 0f;

        // One climate sample feeds every ramp.
        SampleClimate(x, z, out var temperature, out var humidity);
        var cold = ColdOf(temperature);
        var warm = WarmOf(temperature);
        var dry = DryOf(humidity);
        var semiDry = SemiDryOf(humidity);
        // Min, not a product: the dune blend reaches 0.5 exactly where Classify turns desert.
        desertWeight = MathF.Min(warm, dry) * (1f - oceanWeight) * gate;
        aridWeight = AridOf(semiDry, oceanWeight);
        var jungle = JungleOf(temperature, humidity);
        jungleWeight = jungle * (1f - oceanWeight) * gate;
        Wetland.Weights(x, z, temperature, humidity, oceanWeight, out swampWeight, out mangroveWeight);
        swampWeight *= gate;
        mangroveWeight *= gate;
        var province = VolcanicProvince(x, z, oceanWeight);
        beachStrength = WideBeaches.Strength(x, z, oceanWeight, temperature, province) * gate;
        var beach = WideBeaches.Weight(x, z, oceanWeight, beachStrength);
        // A wide beach drains the marsh it opens into
        if (beachStrength > 0f)
        {
            swampWeight *= 1f - beach;
            mangroveWeight *= 1f - beach;
        }
        // A Charred province outranks the frozen line (Classify), so the frost shape fades out across the band below it
        frostWeight = FrostOf(cold, dry) * (1f - oceanWeight) * gate
                      * (1f - MathUtils.SmoothStep(WorldGenerationConfig.VolcanicClassifyThreshold
                          - WorldGenerationConfig.DynamicEcotoneBand, WorldGenerationConfig.VolcanicClassifyThreshold,
                          province));

        return gate < 0.5f ? Biome.Forest : Classify(oceanWeight, cold, warm, dry, semiDry, jungle,
            province, swampWeight, mangroveWeight, beach);
    }

    /// <summary>The wetland weight of (x, z), the larger of the swamp and the mangrove weight: above 0 wherever the
    /// land profile is pulled toward the sea-level marsh, and so wherever the column's water stands at the sea level
    /// (<see cref="WaterBodies.WaterLevelFor"/>). Exactly 0 outside the Dynamic wetlands.</summary>
    internal static float WetlandWeight(float x, float z, float oceanWeight)
    {
        if (WorldSeed.Profile != WorldGenProfile.Dynamic) return 0f;
        SampleClimate(x, z, out var temperature, out var humidity);
        Wetland.Weights(x, z, temperature, humidity, oceanWeight, out var swamp, out var mangrove);
        var wetland = MathF.Max(swamp, mangrove);
        if (wetland <= 0f || !WorldGenerationConfig.BiomesEnabled) return 0f;
        return wetland * (1f - WideBeaches.Weight(x, z, oceanWeight,
            WideBeaches.Strength(x, z, oceanWeight, temperature, VolcanicProvince(x, z, oceanWeight))));
    }

    /// <summary>An independent Dynamic province field; it never changes the climate sample or
    /// the ocean, desert, arid and jungle height weights.</summary>
    internal static float VolcanicProvince(float x, float z, float oceanWeight)
    {
        if (WorldSeed.Profile != WorldGenProfile.Dynamic) return 0f;
        return MathUtils.SmoothStep(WorldGenerationConfig.VolcanicProvinceStart,
            WorldGenerationConfig.VolcanicProvinceEnd, TerrainNoise.VolcanicProvinceNoise.GetNoise(x, z))
            * (1f - oceanWeight) * TerrainRelief.DynamicSpawnClear(x, z);
    }

    /// <summary>
    /// The pure classification rule behind <see cref="BiomeWeights(float, float, out float, out float, out float)"/>,
    /// a 3x3 climate grid: cold land is frozen tundra when dry and taiga otherwise; warm land is
    /// desert when dry, savanna when semi-dry and forest when wet; temperate land is steppe when dry
    /// or semi-dry and forest when wet. So the dry axis reads desert, steppe, tundra and the warm
    /// axis forest, savanna, desert, and a forest (which needs wet air) never separates sand from
    /// snow. Desert is still exactly min(warm, dry) >= 0.5. 0.5 is the midpoint of every smoothstep
    /// ramp in this file, and the same line the desert weight, the border dither and the
    /// surface-water fade are keyed to.
    /// </summary>
    internal static Biome Classify(float oceanWeight, float cold, float warm, float dry, float semiDry,
        float jungle = 0f, float province = 0f, float swamp = 0f, float mangrove = 0f, float beach = 0f)
    {
        if (oceanWeight >= WorldGenerationConfig.OceanShoreWeight) return Biome.Ocean;
        // A wide beach (exactly 0 in the cold and by the volcanic province) wins over whatever land lies behind it
        if (beach >= 0.5f) return Biome.Beach;
        // The old Desert decision wins before the province, including after Dynamic dither.
        if (cold < WorldGenerationConfig.ColdBiomeMinCold && warm >= 0.5f && dry >= 0.5f)
            return Biome.Desert;
        if (province >= WorldGenerationConfig.VolcanicClassifyThreshold) return Biome.Charred;
        // The wetlands need wet, not-cold air (their weights carry both ramps), so they only ever take forest or
        // jungle ground and never border the desert or the snow; the coast's mangrove wins over an inland swamp
        if (cold < WorldGenerationConfig.ColdBiomeMinCold && semiDry < 0.5f && dry < 0.5f)
        {
            if (mangrove >= 0.5f) return Biome.Mangrove;
            if (swamp >= 0.5f) return Biome.Swamp;
        }
        return cold >= WorldGenerationConfig.ColdBiomeMinCold ? dry >= 0.5f ? Biome.Frozen : Biome.Taiga
            : warm >= 0.5f ? semiDry >= 0.5f ? Biome.Savanna
                : jungle >= 0.5f ? Biome.Jungle : Biome.Forest
            : semiDry >= 0.5f || dry >= 0.5f ? Biome.Steppe
            : Biome.Forest;
    }

    /// <summary>The frost weight of the frozen wasteland's own land shape: 0 on the Frozen line of both ramps
    /// (<see cref="WorldGenerationConfig.ColdBiomeMinCold"/> on the cold one, 0.5 on the dry one) and on every
    /// warmer or wetter climate, 1 from <see cref="FrostTerrainConfig.ColdFull"/> and <see cref="FrostTerrainConfig.DryFull"/>
    /// in, so it is above 0 only inside the Frozen climate and fades in across its border. Exactly 0 in a Legacy world.
    /// Scaled by the land share by its callers.</summary>
    internal static float FrostOf(float cold, float dry)
    {
        if (WorldSeed.Profile != WorldGenProfile.Dynamic) return 0f;
        return MathUtils.SmoothStep(WorldGenerationConfig.ColdBiomeMinCold, FrostTerrainConfig.ColdFull, cold)
               * MathUtils.SmoothStep(0.5f, FrostTerrainConfig.DryFull, dry) * FrostTerrainConfig.Enabled;
    }

    /// <summary>The jungle weight: min(hot, soak), the same min-of-two-ramps shape as the desert weight,
    /// so it is exactly 0.5 on the jungle line. Scaled by the land share by its callers.</summary>
    internal static float JungleOf(float temperature, float humidity) =>
        MathF.Min(HotOf(temperature), SoakOf(humidity));

    /// <summary>The pure hot ramp: 0 at or below <see cref="WorldGenerationConfig.TemperatureHotStart"/>, 1
    /// at or above <see cref="WorldGenerationConfig.TemperatureHotEnd"/>.</summary>
    internal static float HotOf(float temperature) =>
        MathUtils.SmoothStep(WorldGenerationConfig.TemperatureHotStart,
            WorldGenerationConfig.TemperatureHotEnd, temperature);

    /// <summary>The pure soaked ramp: 0 at or below <see cref="WorldGenerationConfig.HumiditySoakStart"/>, 1
    /// at or above <see cref="WorldGenerationConfig.HumiditySoakEnd"/>.</summary>
    internal static float SoakOf(float humidity) =>
        MathUtils.SmoothStep(WorldGenerationConfig.HumiditySoakStart,
            WorldGenerationConfig.HumiditySoakEnd, humidity);

    /// <summary>The pure dry ramp: 1 at or below <see cref="WorldGenerationConfig.HumidityDryStart"/>,
    /// 0 at or above <see cref="WorldGenerationConfig.HumidityDryEnd"/>.</summary>
    internal static float DryOf(float humidity) =>
        1f - MathUtils.SmoothStep(WorldGenerationConfig.HumidityDryStart,
            WorldGenerationConfig.HumidityDryEnd, humidity);

    /// <summary>The pure semi-dry ramp, wholly on the wet side of <see cref="DryOf"/>: 1 at or below
    /// <see cref="WorldGenerationConfig.HumiditySemiDryStart"/>, 0 at or above
    /// <see cref="WorldGenerationConfig.HumiditySemiDryEnd"/>.</summary>
    internal static float SemiDryOf(float humidity) =>
        1f - MathUtils.SmoothStep(WorldGenerationConfig.HumiditySemiDryStart,
            WorldGenerationConfig.HumiditySemiDryEnd, humidity);

    /// <summary>The arid weight of a column: its <see cref="SemiDryOf"/> ramp times its land share.</summary>
    internal static float AridOf(float semiDry, float oceanWeight) =>
        semiDry * (1f - oceanWeight) * (WorldGenerationConfig.BiomesEnabled ? 1f : 0f);

    /// <summary>The two humidity ramps as one 0..1 axis, the way the tint climate reads warmth: 0
    /// fully dry, exactly 0.5 between the dry and the semi-dry ramp, 1 wet.</summary>
    internal static float WetnessOf(float humidity) =>
        0.5f * (1f - DryOf(humidity)) + 0.5f * (1f - SemiDryOf(humidity));

    /// <summary>The pure cold ramp behind <see cref="ColdWeight"/>: 1 at or below
    /// <see cref="WorldGenerationConfig.TemperatureColdStart"/>, 0 at or above
    /// <see cref="WorldGenerationConfig.TemperatureColdEnd"/>.</summary>
    internal static float ColdOf(float temperature) =>
        1f - MathUtils.SmoothStep(WorldGenerationConfig.TemperatureColdStart,
            WorldGenerationConfig.TemperatureColdEnd, temperature);

    /// <summary>The pure warm ramp behind <see cref="WarmWeight"/>: 0 at or below
    /// <see cref="WorldGenerationConfig.TemperatureWarmStart"/>, 1 at or above
    /// <see cref="WorldGenerationConfig.TemperatureWarmEnd"/>.</summary>
    internal static float WarmOf(float temperature) =>
        MathUtils.SmoothStep(WorldGenerationConfig.TemperatureWarmStart,
            WorldGenerationConfig.TemperatureWarmEnd, temperature);

    /// <summary>0..1 how cold (x, z) is: 1 in the taiga/frozen band, 0 through the temperate band
    /// and the warm ramp. A biome-generation input, read by the snow and freezing passes to place
    /// their features.</summary>
    public static float ColdWeight(float x, float z)
    {
        SampleClimate(x, z, out var temperature, out _);
        return ColdOf(temperature);
    }

    /// <summary>0..1 how warm (x, z) is: 1 in the desert band, 0 through the temperate band and
    /// the whole cold ramp. A biome-generation input like <see cref="ColdWeight"/>.</summary>
    public static float WarmWeight(float x, float z)
    {
        SampleClimate(x, z, out var temperature, out _);
        return WarmOf(temperature);
    }

    /// <summary>
    /// Under Legacy, nudges a column's biome across the desert's material line inside the blend band, so the
    /// grass-to-sand edge reads as a ragged patchwork instead of a drawn contour. Only the surface
    /// material flips; the height already came from the smooth desert weight, so the ground stays
    /// continuous. A savanna column may take sand (it is always on the warm ramp, so sand never
    /// enters the temperate band); a steppe column never does (it is below the warm line). A desert
    /// column takes the grass biome across the line it actually borders: of the two ramps that bind
    /// desertWeight = min(warm, dry), a binding warmth means the temperate steppe, a binding dryness
    /// the savanna. Forest never borders the desert, so it and every other biome are left alone.
    /// Dynamic uses a second, broader coherent field to interleave all neighboring land biomes
    /// within a bounded climate decision band; the underlying biome and height remain pure.
    /// </summary>
    internal static Biome DitherBiome(float x, float z, Biome biome, float desertWeight)
    {
        if (WorldSeed.Profile != WorldGenProfile.Dynamic)
            return DitherBiome(x, z, biome, 0f, desertWeight);
        BiomeWeights(x, z, out var oceanWeight, out _);
        return DitherBiome(x, z, biome, oceanWeight, desertWeight);
    }

    /// <summary>Dither only the stored material/flora biome; never change the undithered height
    /// and climate classification. Dynamic perturbs a land boundary with one coherent field.</summary>
    internal static Biome DitherBiome(float x, float z, Biome biome, float oceanWeight, float desertWeight)
    {
        if (WorldSeed.Profile == WorldGenProfile.Dynamic)
        {
            var gate = WorldGenerationConfig.BiomesEnabled ? 1f : 0f;
            if (gate < 0.5f) return biome;
            if (biome == Biome.Ocean) return biome;
            SampleClimate(x, z, out var dynamicTemperature, out var dynamicHumidity);
            var cold = ColdOf(dynamicTemperature);
            var warm = WarmOf(dynamicTemperature);
            var dry = DryOf(dynamicHumidity);
            var semiDry = SemiDryOf(dynamicHumidity);
            var jungle = JungleOf(dynamicTemperature, dynamicHumidity);
            var shift = TerrainNoise.EcotoneNoise.GetNoise(x, z) * WorldGenerationConfig.DynamicEcotoneBand;
            var province = VolcanicProvince(x, z, oceanWeight);
            Wetland.Weights(x, z, dynamicTemperature, dynamicHumidity, oceanWeight, out var swamp,
                out var mangrove);
            // An untouched column (both wetland weights exactly 0) keeps them 0, so the wetland dither never reaches
            // past the marsh's own fringe into land whose height it never shaped
            var beach = WideBeaches.Weight(x, z, oceanWeight,
                WideBeaches.Strength(x, z, oceanWeight, dynamicTemperature, province));
            swamp *= 1f - beach;
            mangrove *= 1f - beach;
            var wetShift = swamp > 0f || mangrove > 0f ? shift : 0f;
            return Classify(oceanWeight, cold + shift, warm + shift, dry + shift,
                semiDry + shift, jungle + shift, province + shift, swamp + wetShift, mangrove + wetShift,
                beach > 0f ? beach + shift : 0f);
        }

        if (biome is not (Biome.Savanna or Biome.Desert)) return biome;
        if (MathF.Abs(desertWeight - 0.5f) >= WorldGenerationConfig.BiomeBorderDither) return biome;

        // A coherent field, so whole patches flip: a per-column hash turned the line into a
        // checkerboard instead of a ragged edge.
        if (TerrainNoise.BiomeDitherNoise.GetNoise(x, z) <= 0f) return biome;
        if (biome == Biome.Savanna) return Biome.Desert;

        SampleClimate(x, z, out var temperature, out var humidity);
        return WarmOf(temperature) <= DryOf(humidity) ? Biome.Steppe : Biome.Savanna;
    }
}
