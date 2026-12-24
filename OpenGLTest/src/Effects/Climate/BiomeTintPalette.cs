using VoxelEngine.WorldGen;

namespace VoxelEngine.Effects.Climate;

/// <summary>
/// Which palette a biome-tinted block wears (<see cref="BiomeTint"/>). The grass and foliage palettes are
/// keyed to the same <see cref="TerrainGenerator.Climate"/> axes, the sky palette to the sky frost weight.
/// </summary>
public enum BiomeTintPalette : byte
{
    /// <summary>The grass top and the grass band of its sides
    /// (<see cref="SurfaceShadingConfig.GrassColorWarmWet"/> and its siblings).</summary>
    Grass,

    /// <summary>Leaves, a little darker than the grass
    /// (<see cref="SurfaceShadingConfig.FoliageColorWarmWet"/> and its siblings).</summary>
    Foliage,

    /// <summary>The sky islands' grass, keyed to the sky frost weight instead of the climate
    /// (<see cref="SurfaceShadingConfig.SkyGrassColorMeadow"/> to <see cref="SurfaceShadingConfig.SkyGrassColorFrost"/>).</summary>
    Sky,
}
