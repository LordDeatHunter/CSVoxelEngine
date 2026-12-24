using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Player.Climate;
using VoxelEngine.Weather;

namespace VoxelEngine.Simulation.Weathering;

/// <summary>
/// What the sky and the fires are doing this frame, handed by the authoritative <see cref="World"/> to the random tick
/// and the weather draw: the global <see cref="Weather"/> (each place's own climate turns it into rain or snow,
/// <see cref="LocalWeather"/>), whether the sun is up (<see cref="Daylight"/>) and the lit fire cells
/// (<see cref="Fires"/>, each list live, read and never kept), which <see cref="HeatField"/> counts as heat.
/// </summary>
public readonly record struct WeatheringInputs(WeatherState Weather, bool Daylight, IReadOnlyList<IReadOnlyList<Vector3>> Fires)
{
    /// <summary>A clear day with no fire lit (the tests' default).</summary>
    public static readonly WeatheringInputs Calm = new(WeatherState.Clear, true, []);

    /// <summary>The sky and lit fires of the authoritative <paramref name="world"/> now: its weather at the lighting
    /// clock, day while the sun is over the horizon, and the fire cells the climate warms bodies by
    /// (<see cref="ClimateSurroundings"/>).</summary>
    public static WeatheringInputs Of(World world) =>
        new(world.WeatherNow, !ClimateSurroundings.SkyOf(world).Night, ClimateSurroundings.FiresOf(world));
}
