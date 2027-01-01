namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// One species' numbers among the deer and its kin (<see cref="Deer"/>): its true body height and half width, its
/// walk and run speeds, its jump speed (a goat's is a climber's), how fast a player shoves it aside, and how near
/// (blocks) somebody must come for it to stop and watch and, nearer still, to bolt. <see cref="RestShare"/> is the
/// share of its idle habits that are a daytime rest (it lies down in its sleep clip, <see cref="Animal.Nap"/>) instead
/// of a graze: 0 for a species that only rests at night.
/// </summary>
public readonly record struct GrazerTuning(float Height, float HalfExtent, float WalkSpeed, float RunSpeed,
    float JumpSpeed, float ShoveSpeed, float AlertRangeBlocks, float FleeRangeBlocks, float RestShare = 0f);
