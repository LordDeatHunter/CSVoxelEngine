namespace VoxelEngine.Config;

/// <summary>
/// The frost lands' lesser hunters beside the yeti (<see cref="YetiConfig"/>): the frost stalker, a pale cat that hunts
/// in packs in the open (<c>JungleStalker</c> on <c>StalkerTuning.Frost</c>), and the frost wisp, a small spirit that
/// follows a player, drains their warmth from close by and casts chilling bolts (<c>FrostWisp</c>). Both are made for
/// zone 5's kit (centipede leather and an iron weapon) and live mostly on the frozen wasteland.
/// </summary>
public static class FrostMobConfig
{
    // --- Frost stalker: quicker to spring and to come back than the jungle's, never hidden, and its bite leaves
    // frostburn. A pack of StalkerGroupMin..Max spawns together ---
    public const float StalkerFrozenSpawnWeight = 2.6f;
    public const float StalkerTaigaSpawnWeight = 0.4f;
    public const int StalkerGroupMin = 2;
    public const int StalkerGroupMax = 3;
    public const float StalkerHeight = 1.3f;
    public const float StalkerHalfExtent = 0.6f;
    public const float StalkerShoveSpeed = 2f;
    public const float StalkerWalkSpeed = 2.8f;
    public const float StalkerRunSpeed = 6.4f;
    public const float StalkerJumpSpeed = 8f;
    public const float StalkerNoticeRangeBlocks = 20f;
    public const float StalkerPounceRangeBlocks = 7f;
    public const float StalkerPounceMinBlocks = 2.5f;
    public const float StalkerCrouchSeconds = 0.5f;
    public const float StalkerPounceSpeed = 10.5f;
    public const float StalkerPounceLift = 4.6f;
    public const float StalkerStrikeReach = 2.3f;
    public const int StalkerPounceDamage = 50;
    public const float StalkerKnockbackSpeed = 4.5f;
    public const float StalkerKnockbackLift = 1.5f;
    public const float StalkerRetreatSeconds = 1.5f;
    public const float StalkerPounceCooldownSeconds = 3f;

    /// <summary>The status effect a frost stalker's bite leaves (the frostward charm wards it off).</summary>
    public const string StalkerBiteEffect = "frostburn";

    // --- Frost wisp: it notices a player within WispNoticeRangeBlocks and floats after them, holding
    // WispKeepAwayBlocks off; within WispBoltRangeBlocks with a clear line it casts a bolt every
    // WispCastCooldownSeconds (WispBoltDamage, and WispBoltChill of the cold gauge); anybody within
    // WispDrainRadiusBlocks of it loses warmth at WispDrainPerSecond of the gauge. Hurt, it stays angry for
    // WispAngerSeconds ---
    public const float WispFrozenSpawnWeight = 2.2f;
    public const float WispTaigaSpawnWeight = 0.35f;
    public const int WispGroupMin = 1;
    public const int WispGroupMax = 3;
    public const float WispHeight = 0.9f;
    public const float WispHalfExtent = 0.3f;
    public const float WispShoveSpeed = 3f;
    public const float WispCruiseSpeed = 3.8f;
    public const float WispVerticalSpeed = 2.6f;
    public const float WispAcceleration = 5f;
    public const float WispHoverMinBlocks = 1.3f;
    public const float WispHoverMaxBlocks = 2.8f;
    public const float WispMinClearanceBlocks = 0.8f;
    public const float WispBobBlocks = 0.25f;
    public const float WispBobHz = 0.6f;
    public const float WispNoticeRangeBlocks = 16f;
    public const float WispKeepAwayBlocks = 3f;
    public const float WispBoltRangeBlocks = 9f;
    public const float WispFirstCastDelaySeconds = 1f;
    public const float WispCastCooldownSeconds = 3.2f;
    public const float WispBoltSpeed = 13f;
    public const float WispBoltGravityScale = 0.05f;
    public const float WispBoltLifeSeconds = 1.1f;
    public const int WispBoltDamage = 50;
    public const float WispBoltKnockbackSpeed = 2f;
    public const float WispBoltChill = 0.1f;
    public const float WispDrainRadiusBlocks = 4f;
    public const float WispDrainPerSecond = 0.035f;
    public const float WispAngerSeconds = 12f;
}
