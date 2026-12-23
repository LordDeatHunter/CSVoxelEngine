namespace VoxelEngine.Config;

/// <summary>
/// Tuning for the yeti (<c>Yeti</c>), the frost lands' three-meter brute and zone 5's common hostile mob: made for
/// centipede leather (about iron's armor, and warm) and an iron weapon (see "Progression pacing" in
/// recipes-and-metalworks.md; <c>ZoneLadderTests</c> holds the trade). It fights with four tells: a heavy swipe up
/// close, a two-fisted ground slam whose shock ring a jump or a step back clears, a boulder lobbed on a high arc at
/// whoever keeps their distance, and a roar that builds the cold gauge of everybody near instead of hurting them.
/// Speeds are blocks per second, times seconds, damage hit points.
/// </summary>
public static class YetiConfig
{
    // --- Spawning: a wildlife land rule each for its two biomes (WildlifeSpawnRules.All); many in the frozen
    // wasteland, few in the taiga. It hunts alone or with one mate (GroupMin..GroupMax) ---
    public const float FrozenSpawnWeight = 2.2f;
    public const float TaigaSpawnWeight = 0.35f;
    public const int GroupMin = 1;
    public const int GroupMax = 2;

    // --- Body: about three blocks tall ---
    public const float Height = 3f;
    public const float HalfExtent = 0.8f;

    /// <summary>How long its body lies dying before it goes: the model's whole death clip.</summary>
    public const float DeathSeconds = 1.6f;
    public const float WalkSpeed = 1.9f;

    /// <summary>The loping charge it closes the distance in (its <c>run</c> clip's speed).</summary>
    public const float RunSpeed = 5.2f;

    /// <summary>Farther than this from its target it runs; nearer it walks in, so its blows are readable.</summary>
    public const float RunBeyondBlocks = 4.5f;
    public const float JumpSpeed = 9f;
    public const float ShoveSpeed = 0.3f;

    // --- Temper: it notices a player within NoticeRangeBlocks (horizontally), roars once, then hunts; its anger
    // lasts AngerSeconds past its last sight of them ---
    public const float NoticeRangeBlocks = 22f;
    public const float AngerSeconds = 12f;

    // --- Swipe: a wide right-handed sweep up close, at most every SwipeCooldownSeconds ---
    public const float SwipeReach = 3.1f;
    public const int SwipeDamage = 52;
    public const float SwipeCooldownSeconds = 2.2f;
    public const float SwipeKnockbackSpeed = 7f;
    public const float SwipeKnockbackLift = 3f;

    // --- Slam: both fists driven into the ground SlamForwardBlocks in front of it (the melee clip's wind-up, played
    // SlamWindupFactor times as long, is the telegraph; the ground mark shows the ring). At the impact every player
    // on the ground within SlamRadiusBlocks of that point, their feet within SlamHeightBlocks of it, takes SlamDamage
    // and is thrown back; a jump at the impact or a step out of the ring clears it. Tried with a player within
    // SlamTriggerReach, at most every SlamCooldownSeconds ---
    public const float SlamTriggerReach = 4.2f;
    public const float SlamForwardBlocks = 1.6f;
    public const float SlamRadiusBlocks = 4.2f;
    public const float SlamHeightBlocks = 1.5f;
    public const float SlamWindupFactor = 1.35f;
    public const int SlamDamage = 60;
    public const float SlamKnockbackSpeed = 11f;
    public const float SlamKnockbackLift = 6.5f;
    public const float SlamCooldownSeconds = 7f;

    /// <summary>How long the slam's shock ring runs out over the ground after the impact (its ground mark).</summary>
    public const float SlamRingSeconds = 0.45f;

    // --- Boulder: a rock torn out of the frozen ground and lobbed on the high arc at a player between
    // ThrowMinBlocks and ThrowMaxBlocks with a clear line, at most every ThrowCooldownSeconds (the throw clip's
    // release). It deals BoulderDamage to the one it lands on ---
    public const float ThrowMinBlocks = 6f;
    public const float ThrowMaxBlocks = 24f;
    public const float BoulderFlightSeconds = 0.75f;
    public const float BoulderFlightSecondsPerBlock = 0.035f;
    public const int BoulderDamage = 44;
    public const float BoulderKnockbackSpeed = 6f;
    public const float BoulderKnockbackLift = 3f;

    /// <summary>Half the edge of the cube the boulder touches a body with: about the rock it is drawn as
    /// (<c>frost_boulder.json</c>'s <c>throwSize</c>).</summary>
    public const float BoulderTouchHalfExtent = 0.4f;
    public const float ThrowCooldownSeconds = 6.5f;

    /// <summary>How far in front of it and above its feet the boulder leaves its hands.</summary>
    public const float BoulderReleaseForward = 0.9f;
    public const float BoulderReleaseHeight = 3.1f;

    // --- Roar: at the roar clip's roar event everybody within RoarRadiusBlocks takes RoarChill of cold on their
    // gauge (ClimateExposure.Chill; warm clothes soften it) and no damage. Once when it first notices somebody, then
    // at most every RoarCooldownSeconds with its target inside the radius ---
    public const float RoarRadiusBlocks = 10f;
    public const float RoarChill = 0.2f;
    public const float RoarCooldownSeconds = 16f;

    // --- Looks (FrostMobEffects, YetiGroundMarks; cosmetic, never on a headless server). The slam's wind-up marks
    // the edge of its ring, SlamMarkBandBlocks wide, in the blow color; the impact sends a ring of ShockRingColor out
    // over the ground, heaves it, throws SlamChipCount chips of snow and jolts a camera within SlamShakeRangeBlocks.
    // A roar breathes RoarChipCount chips of frost; a boulder bursts into BoulderChipCount chips where it ends ---
    public const float SlamMarkBandBlocks = 0.5f;
    public static readonly System.Numerics.Vector3 ShockRingColor = new(0.62f, 0.82f, 1f);
    public static readonly System.Numerics.Vector3 SnowChipColor = new(0.78f, 0.87f, 0.96f);
    public const float EffectRangeBlocks = 48f;
    public const int SlamChipCount = 28;
    public const float SlamShakeStrength = 0.4f;
    public const float SlamShakeNearBlocks = 5f;
    public const float SlamShakeRangeBlocks = 28f;
    public const int RoarChipCount = 16;
    public const int BoulderChipCount = 14;
    public const float BoulderShakeStrength = 0.18f;
}
