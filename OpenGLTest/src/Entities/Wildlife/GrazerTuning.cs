namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// One species' numbers among the deer and its kin (<see cref="Deer"/>): its true body height and half width, its
/// walk and run speeds, its jump speed (a goat's is a climber's), how fast a player shoves it aside, and how near
/// (blocks) somebody must come for it to stop and watch and, nearer still, to bolt.
/// </summary>
public readonly record struct GrazerTuning(float Height, float HalfExtent, float WalkSpeed, float RunSpeed,
    float JumpSpeed, float ShoveSpeed, float AlertRangeBlocks, float FleeRangeBlocks);
