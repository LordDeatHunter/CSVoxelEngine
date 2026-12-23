namespace VoxelEngine.Player.Climate;

/// <summary>The sky's part in the cold (<see cref="ClimateProbe.Sample"/>): whether it is night and how hard snow or
/// rain falls (0..1), from the world's clock and weather (<see cref="ClimateSurroundings"/>).</summary>
public readonly record struct ClimateSky(bool Night, float Precipitation)
{
    /// <summary>A clear day.</summary>
    public static readonly ClimateSky ClearDay = new(false, 0f);
}
