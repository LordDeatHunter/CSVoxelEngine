namespace VoxelEngine.WorldGen.Ocean;

/// <summary>Pure habitat-to-floor rule of the near generation.</summary>
internal static class OceanFloorMaterials
{
    internal static OceanFloorMaterial Select(OceanHabitat habitat, float warmth, int depth) =>
        habitat switch
        {
            OceanHabitat.Reef => OceanFloorMaterial.Coral,
            OceanHabitat.MeadowFloor => OceanFloorMaterial.SeaMoss,
            OceanHabitat.DeepPlain or OceanHabitat.Abyss
                when warmth >= WorldFeatureConfig.OceanGlowMossMinWarmth
                     && depth >= WorldFeatureConfig.OceanGlowMossMinDepth
                => OceanFloorMaterial.GlowMoss,
            _ => OceanFloorMaterial.None,
        };

    /// <summary>
    /// Whether the habitat floor covers the column (x, z): habitat floors lie in patches of the
    /// ocean detail noise, so the sediment under them shows in between.
    /// </summary>
    internal static bool Covers(int x, int z) =>
        TerrainNoise.OceanDetailNoise.GetNoise(x, z) >= WorldFeatureConfig.OceanHabitatFloorPatch;
}
