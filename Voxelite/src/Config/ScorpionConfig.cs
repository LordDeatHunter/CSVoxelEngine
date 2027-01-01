namespace VoxelEngine.Config;

/// <summary>
/// Tuning for the giant scorpion (<c>Scorpion</c>) of the desert and its caves: its body and three attacks, and
/// where it spawns. How it clings and steps is shared with the other crawlers (<c>CrawlerConfig</c>). Speeds are
/// blocks per second, lengths blocks.
/// </summary>
public static class ScorpionConfig
{
    // The body is a cube of BodySize (it fits a one-block crawlspace; the tail does not collide).
    public const float BodySize = 0.9f;
    public const float CrawlSpeed = 3f;
    public const float ShoveSpeed = 1.5f;

    // In AttackReach of its target's chest it stings when the sting is off its cooldown (the tail whips over its
    // head: StingDamage and venom for StingVenomScale of the effect's duration), else pinches when the pinch is
    // (the claws snap shut: PinchDamage and a hard shove). Each lands at its clip's impact event.
    public const float AttackReach = 2.1f;
    public const int PinchDamage = 15;
    public const float PinchCooldownSeconds = 1.1f;
    public const float PinchKnockbackSpeed = 6f;
    public const float PinchKnockbackLift = 2.5f;
    public const int StingDamage = 22;
    public const float StingCooldownSeconds = 4f;
    public const float StingKnockbackSpeed = 2f;
    public const float StingKnockbackLift = 1f;
    public const float StingVenomScale = 1.4f;

    // Out of AttackReach, holding a surface, with the target's chest SpitMinRange..SpitMaxRange off in a clear line,
    // it spits venom (first SpitFirstDelaySeconds after it appears, then every SpitCooldownSeconds give or take
    // SpitCooldownJitter) flying at SpitSpeed: SpitDamage (tier-scaled), a SpitKnockbackSpeed nudge and venom for
    // SpitVenomScale of the effect's duration.
    public const float SpitMinRange = 3.5f;
    public const float SpitMaxRange = 10f;
    public const float SpitFirstDelaySeconds = 1f;
    public const float SpitCooldownSeconds = 6f;
    public const float SpitCooldownJitter = 1.5f;
    // Its level range v^2/g must clear SpitMaxRange
    public const float SpitSpeed = 17f;
    public const int SpitDamage = 6;
    public const float SpitKnockbackSpeed = 1f;
    public const float SpitVenomScale = 1f;

    // --- Spawning (CaveMobManager) ---
    // Scorpions take CaveSpawnChance of the spawn floors found in the desert's echo caves (the rest are rolled as
    // in any plain cave). On the desert's surface one try runs every SurfaceSpawnIntervalSeconds around a target
    // not underground, kept only on a desert column, always at night and with DaySpawnChance by day. The mummies' own
    // desert turn runs on the same interval and tries (CaveSurfaceSpawns.TryDesertTurn), and DaySpawnChance is also what
    // sets how common they are by night (PyramidMobConfig.NightSpawnChance).
    public const float CaveSpawnChance = 0.6f;
    public const int CavePackMaxSize = 2;
    public const float SurfaceSpawnIntervalSeconds = 16f;
    public const float DaySpawnChance = 0.3f;
    public const float SurfaceSpawnMinRadius = 24f;
    public const float SurfaceSpawnMaxRadius = 44f;
    public const int SurfaceSpawnTries = 8;
}
