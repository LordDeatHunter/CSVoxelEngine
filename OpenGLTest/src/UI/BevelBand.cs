namespace VoxelEngine.UI;

/// <summary>Which part of a pixel-bevel box a point falls in (<see cref="Bevel.Classify"/>).</summary>
public enum BevelBand
{
    /// <summary>Cut off by a corner's staircase: nothing is drawn.</summary>
    Outside,
    Outline,
    /// <summary>The top and left inner band.</summary>
    Light,
    /// <summary>The bottom and right inner band.</summary>
    Dark,
    Fill,
}
