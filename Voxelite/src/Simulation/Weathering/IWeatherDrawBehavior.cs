using VoxelEngine.Simulation.RandomTicks;

namespace VoxelEngine.Simulation.Weathering;

/// <summary>
/// What the weather does to a column top <see cref="WeatherDraw"/> drew: the snowfall today, and anything else the sky
/// does to exposed blocks (rain on a fire) the same way. A behavior is stateless; it reads through
/// <paramref name="cells"/> and writes only through <see cref="RandomTickCells.Replace"/>, the full edit path.
/// </summary>
internal interface IWeatherDrawBehavior
{
    /// <summary>Whether the behavior can do anything under this frame's sky at all; when no behavior can, the draw
    /// skips its pass (a clear sky costs nothing).</summary>
    bool Active(in WeatheringInputs inputs);

    /// <summary>
    /// How likely the column (x, z) is to be judged this draw, 0..1, before its top is searched (the cheap gate: how
    /// hard it snows there).
    /// </summary>
    float Chance(RandomTickCells cells, in WeatheringInputs inputs, int x, int z);

    /// <summary>Acts on the drawn column (x, z), whose exposed top is the cell (x, y, z) holding
    /// <paramref name="id"/> with <paramref name="state"/>.</summary>
    void Visit(RandomTickCells cells, in WeatheringInputs inputs, int x, int y, int z, ushort id, byte state);
}
