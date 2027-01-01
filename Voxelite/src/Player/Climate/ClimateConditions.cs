namespace VoxelEngine.Player.Climate;

/// <summary>
/// What the climate is doing to one body right now, the input of <see cref="ClimateExposure.Step"/>: where it stands
/// (<paramref name="Heat"/>, <paramref name="Cold"/>), whether it is in water, whether a fire warms it, the cold's
/// aggravations (night, and the precipitation falling on it under the open sky, 0..1) and the storm over it under the
/// open sky (0..1), which worsens heat and cold alike. Read where the world is authoritative by
/// <see cref="ClimateProbe"/>.
/// </summary>
public readonly record struct ClimateConditions(HeatLevel Heat, ColdLevel Cold, bool InWater = false, bool Warmed = false,
    bool Night = false, float Precipitation = 0f, float Storm = 0f)
{
    /// <summary>Neither hot nor cold: both gauges empty.</summary>
    public static readonly ClimateConditions Mild = new(HeatLevel.None, ColdLevel.None);
}
