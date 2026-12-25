using System.Numerics;

namespace VoxelEngine.Config;

/// <summary>
/// Tuning for the Lost Garden's room mobs (<c>Entities/GardenMobs</c>). Numbers follow the difficulty ladder for zone 8
/// against the full magmasteel kit (190 health, 58 armor, a sword that averages about 63 a blow): one blow is worth a
/// cloud golem's, and the two tough kinds (the statue, the boar) last about six of the player's. The three fragile kinds
/// come in numbers, and a small group of them is worth one tough mob (<c>ZoneLadderTests</c>). Health pools are the
/// entity files' <c>hp</c>.
/// </summary>
public static class GardenMobConfig
{
    // --- The garrison (GardenMobManager) ---
    /// <summary>The most garden mobs alive at once: a room's fight and a little of the next room's.</summary>
    public const int MaxAlive = 28;
    /// <summary>A mob this far from every player, horizontally, is let go, like the volcano's guards.</summary>
    public const float DespawnRadiusBlocks = MobConfig.CaveMobDespawnRadiusBlocks;
    /// <summary>The share of a mob's death, at its end, over which what is left of the body shrinks away.</summary>
    public const float DeathFadeShare = 0.2f;

    // --- Woken statue ---
    public const float StatueHeight = 1.85f;
    public const float StatueHalfExtent = 0.35f;
    /// <summary>A heavy tread, well under a walking player's pace; the walk clip is authored at
    /// <see cref="StatueWalkClipSpeed"/>.</summary>
    public const float StatueWalkSpeed = 1.9f;
    public const float StatueWalkClipSpeed = 1.1f;
    public const float StatueJumpSpeed = MobConfig.StepJumpSpeed;
    public const float StatueShoveSpeed = 0.4f;
    /// <summary>How near a player comes before the statue wakes.</summary>
    public const float StatueWakeRadius = 4.5f;
    public const float StatueDeathSeconds = 1.8f;
    /// <summary>The fist: reach, how near it walks, how wide in front of it the committed swing lands (degrees either
    /// side), its hit and its cooldown.</summary>
    public const float StatueMeleeReach = 2.4f;
    public const float StatueStandoffBlocks = 1.5f;
    public const float StatueMeleeHalfAngleDegrees = 60f;
    public const int StatueMeleeDamage = 84;
    public const float StatueMeleeCooldownSeconds = 2.4f;
    public const float StatueKnockbackSpeed = 9f;
    public const float StatueKnockbackLift = 3.5f;
    /// <summary>The slam of both fists: how near it starts one, how far it carries over the ground and up, its hit and its
    /// own cooldown. Jumped or walked out of, never blocked.</summary>
    public const float StatueSlamTriggerReach = 2.6f;
    public const float StatueSlamRadius = 3.2f;
    public const float StatueSlamHeight = 0.9f;
    public const int StatueSlamDamage = 88;
    public const float StatueSlamCooldownSeconds = 7f;
    public const float StatueSlamFirstDelaySeconds = 3f;
    public const float StatueSlamKnockbackSpeed = 7f;
    public const float StatueSlamKnockbackLift = 6f;
    /// <summary>The slam's jolt of a camera near it (ShakeFalloff), and the lighter one of the step off its spot.</summary>
    public const float SlamShakeStrength = 0.5f;
    public const float StepShakeStrength = 0.25f;
    public const float ShakeNearBlocks = 2f;
    public const float ShakeRangeBlocks = 14f;

    // --- Thornling ---
    public const float ThornlingHeight = 0.95f;
    public const float ThornlingHalfExtent = 0.28f;
    /// <summary>Quicker than a walking player, slower than a sprint.</summary>
    public const float ThornlingRunSpeed = 5f;
    public const float ThornlingRunClipSpeed = 4f;
    public const float ThornlingJumpSpeed = MobConfig.StepJumpSpeed;
    public const float ThornlingShoveSpeed = 3f;
    /// <summary>How near a player comes before the bush jumps up, and how far its waking calls the rest of the pack.</summary>
    public const float ThornlingWakeRadius = 5f;
    public const float ThornlingPackWakeRadius = 8f;
    public const float ThornlingDeathSeconds = 0.95f;
    /// <summary>How often a hidden thornling checks that the plant it hides in still stands.</summary>
    public const float ThornlingCoverCheckSeconds = 0.25f;
    public const float ThornlingMeleeReach = 1.6f;
    public const float ThornlingStandoffBlocks = 0.9f;
    /// <summary>A claw or a landed leap.</summary>
    public const int ThornlingHitDamage = 83;
    public const float ThornlingMeleeCooldownSeconds = 2.2f;
    public const float ThornlingKnockbackSpeed = 3f;
    public const float ThornlingKnockbackLift = 1.5f;
    /// <summary>The small leap: the distance it starts from, its launch, how much wider than its body it scratches in the
    /// air, and its cooldown.</summary>
    public const float ThornlingLeapMinBlocks = 2.2f;
    public const float ThornlingLeapMaxBlocks = 4.2f;
    public const float ThornlingLeapSpeed = 7.5f;
    public const float ThornlingLeapLift = 6f;
    public const float ThornlingLeapTouchBlocks = 0.2f;
    public const float ThornlingLeapCooldownSeconds = 4.5f;

    // --- Spitter bloom ---
    /// <summary>The body along the stem, whichever way it grows.</summary>
    public const float BloomHeight = 1.3f;
    public const float BloomHalfExtent = 0.4f;
    public const float BloomDeathSeconds = 1.15f;
    /// <summary>Where the head sits along the stem, and how far in front of it the seeds leave.</summary>
    public const float BloomHeadHeight = 0.875f;
    public const float BloomMouthBlocks = 0.35f;
    /// <summary>How fast the head follows its aim, and how far above or below level it bends (degrees).</summary>
    public const float BloomAimRate = 7f;
    public const float BloomMaxPitchDegrees = 80f;
    /// <summary>How far a bloom with nobody to aim at hangs its head from a ceiling (degrees).</summary>
    public const float BloomCeilingRestPitchDegrees = -55f;
    /// <summary>How often it checks that the block it grows from still stands.</summary>
    public const float BloomHostCheckSeconds = 0.25f;
    /// <summary>The spit: how far it opens fire, the fan (seeds, degrees between two), their speed and share of
    /// gravity (an arc a player reads), their hit, and the time from one spit to the next.</summary>
    public const float BloomSpitMaxRange = 17f;
    public const int BloomSeedCount = 3;
    public const float BloomFanDegrees = 13f;
    public const float BloomSeedSpeed = 15f;
    public const float BloomSeedGravityScale = 0.4f;
    public const int BloomSeedDamage = 83;
    public const float BloomSeedKnockbackSpeed = 3f;
    public const float BloomSpitCooldownSeconds = 4f;
    public const float BloomFirstSpitDelaySeconds = 0.8f;
    /// <summary>After a spit it stays shut this long, and a blow on the shut bud does this share of its damage.</summary>
    public const float BloomShutSeconds = 1.6f;
    public const float BloomShutDamageShare = 0.25f;
    /// <summary>The snap at somebody close: weak, the reason to get close.</summary>
    public const float BloomSnapReach = 2.1f;
    public const int BloomSnapDamage = 66;
    public const float BloomSnapCooldownSeconds = 2.4f;
    public const float BloomSnapKnockbackSpeed = 4f;
    public const float BloomSnapKnockbackLift = 2f;

    // --- Moss boar ---
    public const float BoarHeight = 1.35f;
    public const float BoarHalfExtent = 0.55f;
    public const float BoarWalkSpeed = 2.4f;
    public const float BoarWalkClipSpeed = 1.8f;
    public const float BoarJumpSpeed = MobConfig.StepJumpSpeed;
    public const float BoarShoveSpeed = 0.6f;
    public const float BoarDeathSeconds = 1.5f;
    /// <summary>The gore, its blow up close.</summary>
    public const float BoarGoreReach = 2.2f;
    public const float BoarStandoffBlocks = 1.4f;
    public const float BoarGoreHalfAngleDegrees = 70f;
    public const int BoarGoreDamage = 84;
    public const float BoarGoreCooldownSeconds = 2.6f;
    public const float BoarGoreKnockbackSpeed = 9f;
    public const float BoarGoreKnockbackLift = 4f;
    /// <summary>The charge: the distance it starts from, its pace (well over a sprint), how far past where its target stood
    /// it runs, and the bounds of a run in blocks and seconds.</summary>
    public const float BoarChargeMinBlocks = 4f;
    public const float BoarChargeMaxBlocks = 18f;
    public const float BoarChargeMaxRise = 1.6f;
    public const float BoarChargeSpeed = 10.5f;
    public const float BoarChargeClipSpeed = 8f;
    public const float BoarChargeOverrunBlocks = 4f;
    public const float BoarChargeMinRunBlocks = 6f;
    public const float BoarChargeMaxRunBlocks = 18f;
    public const float BoarChargeMaxSeconds = 2.2f;
    public const float BoarChargeCooldownSeconds = 5f;
    public const float BoarFirstChargeDelaySeconds = 1f;
    public const int BoarChargeDamage = 94;
    public const float BoarChargeTouchBlocks = 0.25f;
    public const float BoarChargeKnockbackSpeed = 15f;
    public const float BoarChargeKnockbackLift = 5f;
    /// <summary>The stroke of the pawing at which the line of the charge is fixed: what is left of the clip is the time to
    /// step out of it.</summary>
    public const int BoarLockStroke = 3;
    /// <summary>A charge that keeps less than this share of its pace after touching a block ran into it; more, and it only
    /// brushed past.</summary>
    public const float BoarGrazeSpeedShare = 0.6f;
    /// <summary>How long it reels after running into a wall, and how much harder a blow bites meanwhile.</summary>
    public const float BoarStunSeconds = 2.6f;
    public const float BoarStunDamageFactor = 1.5f;
    public const float BoarStunShakeStrength = 0.4f;
    /// <summary>A harrying boar's reach for a target, and how long it keeps to one before it looks again.</summary>
    public const float BoarHarryRadiusBlocks = 40f;
    public const float BoarHarryHoldSeconds = 2f;

    // --- Drift spore ---
    public const float SporeHeight = 1.2f;
    public const float SporeHalfExtent = 0.35f;
    /// <summary>Its flight: quick sideways, slow up and down (<see cref="VoxelEngine.Entities.FlightTuning"/>).</summary>
    public const float SporeDriftSpeed = 6f;
    public const float SporeVerticalSpeed = 0.8f;
    public const float SporeAcceleration = 2.2f;
    public const float SporeHoverMinBlocks = 1f;
    public const float SporeHoverMaxBlocks = 2.2f;
    public const float SporeMinClearanceBlocks = 0.6f;
    public const float SporeBobBlocks = 0.2f;
    public const float SporeBobHz = 0.35f;
    public const float SporeFlyClipSpeed = 4f;
    public const float SporeShoveSpeed = 4f;
    public const float SporeDeathSeconds = 0.95f;
    /// <summary>How far above or below the height it spawned at it ever aims, so it stays inside its room.</summary>
    public const float SporeHeightBandBlocks = 1.5f;
    /// <summary>The height over a target's eye it would like, inside that band.</summary>
    public const float SporeOverTargetBlocks = 0.8f;
    /// <summary>The ring round its target it drifts on, how far round it one drift may carry (degrees either side) and how
    /// long it keeps to one.</summary>
    public const float SporeRingMinBlocks = 6.5f;
    public const float SporeRingMaxBlocks = 10.5f;
    public const float SporeDriftTurnDegrees = 75f;
    public const float SporeDriftMinSeconds = 1.3f;
    public const float SporeDriftMaxSeconds = 2.8f;
    public const float SporeDriftArriveBlocks = 0.9f;
    public const int SporeDriftTries = 6;
    /// <summary>How long one thrown out of the Old Bloom flies before it drifts; its throw dies away over it.</summary>
    public const float SporeThrownSeconds = 0.9f;
    /// <summary>Its pace with nobody near, and while it gathers a shot.</summary>
    public const float SporeIdlePace = 0.3f;
    public const float SporeShootingPace = 0.35f;
    /// <summary>The seed bolt: straight, at where the target stands when it leaves.</summary>
    public const float SporeShotRange = 18f;
    public const float SporeShotSpeed = 17f;
    public const float SporeShotLifeSeconds = 2.5f;
    public const int SporeShotDamage = 83;
    public const float SporeShotKnockbackSpeed = 3f;
    public const float SporeShotCooldownSeconds = 3.2f;
    public const float SporeFirstShotDelaySeconds = 1.2f;
    /// <summary>The warm light its body fills with before the shot: a linear color and how much of it at the brightest.</summary>
    public static readonly Vector3 SporeGlowColor = new(1f, 0.55f, 0.16f);
    public const float SporeGlowShare = 0.65f;

    // --- Looks (GardenMobEffects; cosmetic, never on a headless server) ---
    public const float EffectRangeBlocks = 40f;
    public static readonly Vector3 StoneChipColor = new(0.62f, 0.59f, 0.52f);
    public static readonly Vector3 LeafChipColor = new(0.28f, 0.56f, 0.22f);
    public static readonly Vector3 PetalChipColor = new(0.86f, 0.3f, 0.42f);
    public static readonly Vector3 EarthChipColor = new(0.42f, 0.3f, 0.18f);
    public static readonly Vector3 GlowChipColor = new(1f, 0.8f, 0.4f);
}
