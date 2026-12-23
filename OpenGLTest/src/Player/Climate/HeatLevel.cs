namespace VoxelEngine.Player.Climate;

/// <summary>How hot the place a body stands in is (<see cref="ClimateProbe"/>).</summary>
public enum HeatLevel : byte
{
    /// <summary>Not hot: the heat gauge empties.</summary>
    None,

    /// <summary>The scorchlands and the rest of the charred land, near enough the surface: cooling gear's
    /// <c>cooling</c> share protects.</summary>
    Scorch,

    /// <summary>Hell (anywhere at or under the barrier) or the volcano (anywhere over its footprint): faster, and only the
    /// <c>deepCooling</c> share protects.</summary>
    Deep,
}
