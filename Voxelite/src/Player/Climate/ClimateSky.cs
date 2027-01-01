namespace VoxelEngine.Player.Climate;

/// <summary>The sky's part in the climate (<see cref="ClimateProbe.Sample"/>): whether it is night, how hard snow or
/// rain falls and how hard it storms (each 0..1), from the world's clock and weather
/// (<see cref="ClimateSurroundings"/>).</summary>
public readonly record struct ClimateSky(bool Night, float Precipitation, float Storm = 0f)
{
    /// <summary>A clear day.</summary>
    public static readonly ClimateSky ClearDay = new(false, 0f);
}
