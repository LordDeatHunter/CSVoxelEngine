namespace VoxelEngine.Content.Shapes;

/// <summary>What a tap aimed at a cell finds (<see cref="TapHoles.Classify"/>).</summary>
public enum TapSpot
{
    /// <summary>No tap hole there: another block, a branch, a placed log or the wrong side of a tapped cell.</summary>
    NotAHole,

    /// <summary>A trunk of a tapped wood that is still too thin to carry holes.</summary>
    TooYoung,

    /// <summary>The tap hole itself, on the face that was aimed at.</summary>
    Hole,
}
