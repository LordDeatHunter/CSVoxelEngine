namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// One <see cref="SkittishCritter"/> species' numbers: its drawn body height and half width, its stroll speed, how
/// many times that it bolts at, how near (blocks) somebody must come to send it off, its jump speed (up a step),
/// and the upward speed of one hop for a species that moves only in hops (0 for a walker).
/// </summary>
public readonly record struct SkittishTuning(float Height, float HalfExtent, float WalkSpeed, float DartFactor,
    float RangeBlocks, float JumpSpeed, float HopSpeed = 0f);
