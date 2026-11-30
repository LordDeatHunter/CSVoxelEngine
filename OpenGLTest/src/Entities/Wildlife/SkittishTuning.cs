namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// One <see cref="SkittishCritter"/> species' numbers: its drawn body height and half width, its stroll speed, how
/// many times that it bolts at, how near (blocks) somebody must come to send it off, and its jump speed (a hopper's
/// is a big one).
/// </summary>
public readonly record struct SkittishTuning(float Height, float HalfExtent, float WalkSpeed, float DartFactor,
    float RangeBlocks, float JumpSpeed);
