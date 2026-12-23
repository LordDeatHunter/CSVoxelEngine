namespace VoxelEngine.Config;

/// <summary>
/// Tuning for the giant scarab (<c>GiantScarab</c>), the armored beetle of the desert's caves that also walks the
/// sand at night: its body, where it spawns, the snap of its jaws, the telegraphed horn charge that throws its
/// target back, and the shell that turns most of a blow from the front. Made for the desert's kit (zone 1 of the
/// progression ladder, <c>ZoneLadderTests</c>) beside the scorpion: slower blows, a little more health, and a
/// charge a side step answers. Speeds are blocks per second, times seconds, damage hit points.
/// </summary>
public static class GiantScarabConfig
{
    // --- Spawning. In the desert's echo caves CaveSpawnChance of the underground wildlife turns search a dark
    // floor for one (the rats' search, their own ring). On the desert's sand it is a rule of the night
    // (SurfaceSpawnWeight, WildlifeSpawnRules.All), and never more than SurfaceMaxNearby of them within
    // SurfaceCrowdRadiusBlocks of the spot ---
    public const float CaveSpawnChance = 0.35f;
    public const float SurfaceSpawnWeight = 0.6f;
    public const int SurfaceMaxNearby = 2;
    public const float SurfaceCrowdRadiusBlocks = 72f;

    // --- Leaving. Under the open sky (sun light at or above OpenSkyLight of 15 where it stands) once the night has
    // thinned to LeaveNightFactor, it digs in (its burrow clip) and is gone, unless it was hit within
    // HurtMemorySeconds; it looks every SkyCheckSeconds ---
    public const float LeaveNightFactor = 0.25f;
    public const int OpenSkyLight = 10;
    public const float SkyCheckSeconds = 1f;
    public const float HurtMemorySeconds = 10f;

    // --- Body: a block and a half long, about three quarters of a block to the top of the shell ---
    public const float Height = 0.8f;
    public const float HalfExtent = 0.6f;
    public const float WalkSpeed = 2.2f;
    public const float JumpSpeed = 7f;
    public const float ShoveSpeed = 0.5f;
    public const float DeathSeconds = 1.3f;
    public const float NoticeRangeBlocks = 11f;

    // --- Snap: the jaws, up close, at most every SnapCooldownSeconds ---
    public const float SnapReach = 1.9f;
    public const int SnapDamage = 13;
    public const float SnapCooldownSeconds = 1.5f;
    public const float SnapKnockbackSpeed = 3f;
    public const float SnapKnockbackLift = 1f;

    // --- Charge. With its target ChargeMin..MaxRangeBlocks off in plain sight it plays its tell (the windup clip:
    // horn down, two scrapes of the forelegs), then runs straight along the way it faced at the release at
    // ChargeSpeed for at most ChargeSeconds, without turning. Whoever its body touches takes ChargeDamage and is
    // thrown back; a charge that touched no player, or was stopped (under ChargeStallFraction of its speed after
    // ChargeStallGraceSeconds), ends winded (the daze clip). The next comes ChargeCooldownMin..MaxSeconds later; its
    // first no sooner than FirstChargeDelaySeconds after it appeared ---
    public const float FirstChargeDelaySeconds = 0.8f;
    public const float ChargeMinRangeBlocks = 3.5f;
    public const float ChargeMaxRangeBlocks = 10f;
    public const float ChargeSpeed = 9.5f;
    public const float ChargeSeconds = 1.3f;
    public const float ChargeStallFraction = 0.35f;
    public const float ChargeStallGraceSeconds = 0.3f;
    public const int ChargeDamage = 20;
    public const float ChargeKnockbackSpeed = 13f;
    public const float ChargeKnockbackLift = 6.5f;
    public const float ChargeCooldownMinSeconds = 4f;
    public const float ChargeCooldownMaxSeconds = 6.5f;

    // --- Shell: a blow from within ShellHalfAngleDegrees of its front deals only ShellFrontShare; one from behind,
    // from the side or from below its feet deals all of it, and while it is winded every blow deals
    // WindedDamageFactor ---
    public const float ShellHalfAngleDegrees = 65f;
    public const float ShellFrontShare = 0.35f;
    public const float WindedDamageFactor = 1.5f;
}
