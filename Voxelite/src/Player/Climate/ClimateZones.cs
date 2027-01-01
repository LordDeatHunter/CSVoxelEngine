using VoxelEngine.WorldGen;

namespace VoxelEngine.Player.Climate;

/// <summary>
/// Which climate a place has, as a pure rule over what <see cref="ClimateProbe"/> reads of it (GL-free, world-free):
/// hell (an eye at or under <see cref="WorldGenerationConfig.BarrierTopY"/>) and the volcano (an eye over a volcano's
/// footprint) are the deep heat at any depth; up in the sky layer (from <see cref="SkyIslandConfig.CloudSeaBottomY"/>)
/// there is none; otherwise, on the ground and in the caves all the way down to hell, the charred land is the scorch, the
/// frozen wasteland the frozen cold and the taiga the taiga's cold. A snowy peak of any other biome is as cold as the
/// taiga, but only to <see cref="ClimateConfig.ShelterDepthBlocks"/> under its top: altitude makes that cold, not the biome.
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
        if (eyeY >= SkyIslandConfig.CloudSeaBottomY)
            return (HeatLevel.None, ColdLevel.None);
        return surface switch
        {
            Biome.Charred => (HeatLevel.Scorch, ColdLevel.None),
            Biome.Frozen => (HeatLevel.None, ColdLevel.Frozen),
            Biome.Taiga => (HeatLevel.None, ColdLevel.Taiga),
            _ => (HeatLevel.None, snowyPeak && !IsDeep(eyeY, surfaceHeight) ? ColdLevel.Taiga : ColdLevel.None),
        };
    }

    /// <summary>Whether an eye at <paramref name="eyeY"/> is too deep under a terrain top of
    /// <paramref name="surfaceHeight"/> for the sky (night, weather, altitude) to reach it.</summary>
    public static bool IsDeep(int eyeY, int surfaceHeight) => eyeY < surfaceHeight - ClimateConfig.ShelterDepthBlocks;
}
