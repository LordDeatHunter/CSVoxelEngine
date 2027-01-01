namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// The numbers one bear species lives by (<see cref="Bear"/>, <see cref="BearConfig"/>): its body, its paces, how near a
/// player may come before it turns on them (<see cref="NoticeRangeBlocks"/>), how long it stays angry past its last sight
/// of them, and its two blows. Blocks, seconds, blocks per second and hit points.
/// </summary>
public readonly record struct BearTuning(float Height, float HalfExtent, float WalkSpeed, float RunSpeed,
    float NoticeRangeBlocks, float AngerSeconds,
    float SwipeReach, int SwipeDamage, float SwipeCooldownSeconds, int SlamDamage, float SlamCooldownSeconds,
    BodyPart[] Boxes);
