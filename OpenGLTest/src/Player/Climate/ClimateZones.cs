using VoxelEngine.WorldGen;

namespace VoxelEngine.Player.Climate;

/// <summary>
/// Which climate a place has, as a pure rule over what <see cref="ClimateProbe"/> reads of it (GL-free, world-free):
/// hell (an eye at or under <see cref="WorldGenerationConfig.BarrierTopY"/>) and the volcano (an eye over a volcano's
/// footprint) are the deep heat at any depth; an eye more than <see cref="ClimateConfig.ShelterDepthBlocks"/> under its
/// column's terrain top, or up in the sky layer (from <see cref="SkyIslandConfig.CloudSeaBottomY"/>), is sheltered from
/// the surface climate; otherwise the charred land is the scorch, the frozen wasteland the frozen cold, and the taiga or
/// a snowy peak of any other biome the taiga's cold.
/// </summary>
public static class ClimateZones
{
    /// <summary>The heat and cold of an eye at world y <paramref name="eyeY"/> over a column of
    /// <paramref name="surface"/> biome whose terrain top is <paramref name="surfaceHeight"/>; <paramref name="volcano"/>
    /// when the column lies in a volcano's footprint, <paramref name="snowyPeak"/> when its top is snowed by altitude.</summary>
    public static (HeatLevel Heat, ColdLevel Cold) At(int eyeY, Biome surface, int surfaceHeight, bool volcano,
        bool snowyPeak)
    {
        if (eyeY <= WorldGenerationConfig.BarrierTopY || volcano)
            return (HeatLevel.Deep, ColdLevel.None);
        if (eyeY < surfaceHeight - ClimateConfig.ShelterDepthBlocks || eyeY >= SkyIslandConfig.CloudSeaBottomY)
            return (HeatLevel.None, ColdLevel.None);
        return surface switch
        {
            Biome.Charred => (HeatLevel.Scorch, ColdLevel.None),
            Biome.Frozen => (HeatLevel.None, ColdLevel.Frozen),
            Biome.Taiga => (HeatLevel.None, ColdLevel.Taiga),
            _ => (HeatLevel.None, snowyPeak ? ColdLevel.Taiga : ColdLevel.None),
        };
    }
}
