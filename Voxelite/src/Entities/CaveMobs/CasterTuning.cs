namespace VoxelEngine.Entities.CaveMobs;

/// <summary>
/// The numbers of one <see cref="CaveCaster"/> kind, from its <c>MobConfig</c> block: its body, gait and shove, the
/// band it keeps from its target, its cast pace (a fresh caster's first delay, the cooldown and its random jitter)
/// and its missile's launch speed and base damage (scaled by the tier). The band must stay inside the missile's level
/// range <c>ShotSpeed^2 / ThrownProjectile.Gravity</c>.
/// </summary>
public readonly record struct CasterTuning(
    float Height,
    float HalfExtent,
    float WalkSpeed,
    float JumpSpeed,
    float ShoveSpeed,
    float MinRange,
    float MaxRange,
    float FirstCastDelaySeconds,
    float CooldownSeconds,
    float CooldownJitter,
    float ShotSpeed,
    int ShotDamage);
