namespace VoxelEngine.Config;

/// <summary>
/// Tuning for the King Crab (<c>KingCrab</c>), the sandy beaches' miniboss: its body, its notice and anger, the pinch,
/// the telegraphed two-claw slam and the claws-up guard that turns most of a frontal blow. Balanced against the dire
/// boar (one huge gore off a charge) and the goblin chieftain (quick blows behind a shield): slower than both, with a
/// pool between theirs, a pinch about a chieftain's stab and a slam a dodge or a jump back escapes. Speeds are blocks
/// per second, times seconds, damage hit points.
/// </summary>
public static class KingCrabConfig
{
    // --- Spawning: on a crab beach's ground (WildlifeSpawnRules.All), rare beside the crab's CrabSpawnWeight, and the
    // miniboss rules (MobCaps.AllowsMiniboss) on top ---
    public const float SpawnWeight = 0.03f;

    // --- Body: about three blocks across and a block and a half tall ---
    public const float Height = 1.5f;
    public const float HalfExtent = 1.4f;

    /// <summary>How long its body lies dying before it goes: the model's whole death clip (the default cuts it off).</summary>
    public const float DeathSeconds = 1.7f;
    public const float WalkSpeed = 1.3f;
    public const float ChaseSpeedFactor = 1.9f;
    public const float JumpSpeed = 6f;
    public const float ShoveSpeed = 0.3f;

    // --- Temper: a player within NoticeRangeBlocks (horizontally) is noticed; it raises its claws once (threaten),
    // then goes after them, and its anger lasts AngerSeconds past its last sight of them ---
    public const float NoticeRangeBlocks = 9f;
    public const float AngerSeconds = 10f;

    // --- Pinch: up close, at most every PinchCooldownSeconds ---
    public const float PinchReach = 2.6f;
    public const int PinchDamage = 18;
    public const float PinchCooldownSeconds = 1.6f;
    public const float PinchKnockbackSpeed = 4f;
    public const float PinchKnockbackLift = 2f;

    // --- Slam: both claws brought down on the sand SlamForwardBlocks in front of it (the slam clip's wind-up is the
    // telegraph); at the impact event every player whose feet are within SlamRadiusBlocks of that point and
    // SlamHeightBlocks of the ground takes SlamDamage and is thrown back. Tried when a player is within
    // SlamTriggerReach, at most every SlamCooldownSeconds ---
    public const float SlamTriggerReach = 3.4f;
    public const float SlamForwardBlocks = 1.8f;
    public const float SlamRadiusBlocks = 2.2f;
    public const float SlamHeightBlocks = 1f;
    public const int SlamDamage = 28;
    public const float SlamKnockbackSpeed = 11f;
    public const float SlamKnockbackLift = 6f;
    public const float SlamCooldownSeconds = 6f;

    // --- Guard: with a player within GuardReach it holds its claws up before its face for GuardHoldSeconds, at most
    // every GuardCooldownSeconds after it lowers them; a blow from within GuardHalfAngleDegrees of its front then
    // deals only GuardFrontShare of its damage, so flanking pays ---
    public const float GuardReach = 5f;
    public const float GuardHoldSeconds = 1.8f;
    public const float GuardCooldownSeconds = 3.2f;
    public const float GuardHalfAngleDegrees = 60f;
    public const float GuardFrontShare = 0.25f;
}
