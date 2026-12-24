namespace VoxelEngine.Simulation.Pyramids;

/// <summary>
/// When the desert's mummies come and go on the surface (GL-free): a spawn turn at night places one by its roll
/// (<see cref="PyramidMobConfig.SurfaceSpawnChance"/>), never by day; and by day a mummy standing outside every pyramid
/// sinks back into the sand, while one inside a pyramid keeps to its halls at any hour.
/// </summary>
public static class PyramidMobRules
{
    /// <summary>Whether a surface spawn turn places a mummy, by <paramref name="roll"/> (0..1).</summary>
    public static bool Surfaces(bool night, float roll) => night && roll < PyramidMobConfig.SurfaceSpawnChance;

    /// <summary>Whether a mummy sinks back into the sand: by day, outside every pyramid.</summary>
    public static bool Sinks(bool night, bool inPyramid) => !night && !inPyramid;
}
