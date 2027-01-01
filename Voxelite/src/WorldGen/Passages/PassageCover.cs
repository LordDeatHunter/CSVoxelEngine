namespace VoxelEngine.WorldGen.Passages;

/// <summary>What the rock and the ground of a passage's column wear (<see cref="PassageDressing"/>).</summary>
internal enum PassageCover : byte
{
    /// <summary>The way itself: turf where the light reaches.</summary>
    Way,

    /// <summary>Broken rock: the rubble banked at the foot of a wall, a cutting's side, the face of a wall.</summary>
    Broken,

    /// <summary>Rock nobody sees, left as it is.</summary>
    Buried,
}
