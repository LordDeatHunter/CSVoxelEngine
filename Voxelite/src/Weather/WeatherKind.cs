namespace VoxelEngine.Weather;

/// <summary>The kinds of weather a spell can be (<see cref="WeatherCycle"/>). What actually falls (rain, snow or blown
/// dust) is the eye's climate's business (<see cref="LocalWeather"/>), not the kind's.</summary>
public enum WeatherKind : byte
{
    Clear = 0,
    Overcast = 1,
    Rain = 2,
    Storm = 3,
}
