namespace VoxelEngine.Simulation.Pyramids;

/// <summary>
/// When the desert's mummies come and go on the surface (GL-free): a desert spawn turn (at the scorpions' interval)
/// places one by <see cref="PyramidMobConfig.NightSpawnChance"/> at night, which makes them as common as scorpions are by
/// day, and by the small <see cref="PyramidMobConfig.DaySpawnChance"/> by day; and by day a mummy standing outside every
/// pyramid sinks back into the sand once its leave is spent (a night one has none, so it goes at dawn; one that rose by
/// day has <see cref="PyramidMobConfig.DayRiserStaySeconds"/>), while one inside a pyramid keeps to its halls at any hour.
/// </summary>
public static class PyramidMobRules
{
    /// <summary>Whether a surface spawn turn places a mummy, by <paramref name="roll"/> (0..1).</summary>
    public static bool Surfaces(bool night, float roll) =>
        roll < (night ? PyramidMobConfig.NightSpawnChance : PyramidMobConfig.DaySpawnChance);

    /// <summary>Whether a mummy sinks back into the sand: by day, outside every pyramid, with no
    /// <paramref name="dayLeave"/> (seconds) left.</summary>
    public static bool Sinks(bool night, bool inPyramid, float dayLeave) => !night && !inPyramid && dayLeave <= 0f;
}
