namespace VoxelEngine.Entities.CaveMobs;

/// <summary>
/// The numbers of one <see cref="MeleeBrute"/> kind, from its <c>MobConfig</c> block: its body, gait and shove, how far
/// and how often it swings, the blow's base damage (scaled by the tier), its knockback and how long it sets a target
/// burning (a share of the effect's duration).
/// </summary>
public readonly record struct BruteTuning(
    float Height,
    float HalfExtent,
    float WalkSpeed,
    float JumpSpeed,
    float ShoveSpeed,
    float MeleeReach,
    float StandoffBlocks,
    int MeleeDamage,
    float MeleeCooldownSeconds,
    float KnockbackSpeed,
    float KnockbackLift,
    float BurnScale);
