namespace VoxelEngine.Config;

/// <summary>
/// Tuning for the triceratops (<c>Triceratops</c>): a calm grazer of the underground jungle until it is hurt or crowded, the
/// charge it cannot turn out of, the daze a rock wall gives it, and what it takes to win it over. Ridden it is the slow and
/// sturdy mount (its pace is in <c>entities/triceratops.json</c>). Speeds are blocks per second, times seconds, damage hit
/// points.
/// </summary>
public static class TriceratopsConfig
{
    // --- Body: three blocks to the top of the frill, six from the horns to the tail ---
    public const float Height = 2.6f;
    public const float HalfExtent = 1.15f;
    public const float ShoveSpeed = 0.6f;
    public const float WalkSpeed = 1.6f;
    public const float JumpSpeed = 9f;
    public const float DeathSeconds = 3f;
    public const float GrazeMinSeconds = 7f;
    public const float GrazeMaxSeconds = 20f;

    // --- Its temper: a player who stands within CrowdRangeBlocks for CrowdSeconds (half as far for one who sneaks), or hurts
    // it, angers it for AngerSeconds past the last sight of them ---
    public const float CrowdRangeBlocks = 4.5f;
    public const float CrowdSeconds = 2.5f;
    public const float AngerSeconds = 14f;
    public const float AngerRangeBlocks = 32f;

    // --- The charge: from ChargeMin..MaxRangeBlocks, after pawing the ground (the windup clip), a straight line at
    // ChargeSpeed for at most ChargeSeconds. It hurts through armor and throws whoever it meets ---
    public const float ChargeMinRangeBlocks = 5f;
    public const float ChargeMaxRangeBlocks = 20f;
    public const float ChargeSpeed = 12f;
    public const float ChargeSeconds = 2.4f;
    public const float ChargeStallGraceSeconds = 0.5f;
    public const float ChargeStallFraction = 0.35f;
    public const float ChargeCooldownMinSeconds = 3f;
    public const float ChargeCooldownMaxSeconds = 5f;
    public const int ChargeDamage = 68;
    public const float ChargeKnockbackSpeed = 17f;
    public const float ChargeKnockbackLift = 8f;

    // --- The gore: anybody in front within GoreReach of its middle ---
    public const float GoreReach = 4.2f;
    public const float GoreCooldownSeconds = 2f;
    public const int GoreDamage = 45;
    public const float GoreKnockbackSpeed = 9f;
    public const float GoreKnockbackLift = 4f;

    // --- The crash: rock or a full-thick trunk within CrashAheadBlocks of its middle, CrashLowBlocks to CrashHighBlocks over
    // its feet, stops the charge and dazes it. After WearMin..Max such crashes, each within WearMemorySeconds of the last, it
    // is worn out: it lies dazed for WornOutSeconds and eats from a hand. One more crash is enough when nobody fed it then ---
    public const float CrashAheadBlocks = 2.9f;
    public const float CrashLowBlocks = 1.5f;
    public const float CrashHighBlocks = 2.3f;
    public const float CrashHalfWidthBlocks = 0.6f;
    public const int WearMin = 2;
    public const int WearMax = 3;
    public const float WearMemorySeconds = 120f;
    public const float WornOutSeconds = 14f;
    public const float DazedDamageFactor = 1.4f;

    // --- The ridden ram: its rider's, never against players or anybody's tamed animals ---
    public const int RamDamage = 55;
    public const float RamKnockbackSpeed = 15f;

    // --- What rams: the horned head, RamAheadBlocks before its middle ---
    public const float RamAheadBlocks = 1.9f;
    public const float RamHalfExtent = 1.2f;
}
