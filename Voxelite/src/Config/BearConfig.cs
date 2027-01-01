using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;

namespace VoxelEngine.Config;

/// <summary>
/// Tuning for the bears (<see cref="Bear"/>): the brown bear of the forest and its cold-land alternative, the polar bear.
/// Both are neutral at a distance and turn on a player who comes near, or hurts them, after one short roar. Speeds are blocks per second, times seconds, damage hit points.
/// </summary>
public static class BearConfig
{
    // --- Spawning (WildlifeSpawnRules.All), relative weights. What counts is the share of a biome's whole table: the brown
    // bear is a third of the boar's in the forest and far over the dire boar's; the polar bear's share of the frozen
    // wasteland is well over its share of the taiga ---
    public const float BrownSpawnWeight = 1f;
    public const float PolarFrozenSpawnWeight = 1.9f;
    public const float PolarTaigaSpawnWeight = 0.5f;

    // --- The two species. The polar bear is taller, leaner and quicker, and minds a player from further off ---
    public static readonly BearTuning Brown = new(Height: 1.9f, HalfExtent: 0.8f, WalkSpeed: 1.7f, RunSpeed: 7.8f,
        NoticeRangeBlocks: 8f, AngerSeconds: 9f,
        SwipeReach: 2.8f, SwipeDamage: 26, SwipeCooldownSeconds: 1.8f, SlamDamage: 38, SlamCooldownSeconds: 7f,
        Boxes: [new(1.35f, 0f, 1.2f, 0.45f, 0.5f), new(0.4f, 0f, 1.1f, 0.75f, 0.9f), new(-0.7f, 0f, 0.95f, 0.7f, 0.85f)]);

    public static readonly BearTuning Polar = new(Height: 2f, HalfExtent: 0.8f, WalkSpeed: 1.8f, RunSpeed: 8.3f,
        NoticeRangeBlocks: 12f, AngerSeconds: 12f,
        SwipeReach: 3f, SwipeDamage: 36, SwipeCooldownSeconds: 1.7f, SlamDamage: 48, SlamCooldownSeconds: 6f,
        Boxes: [new(1.65f, 0f, 1.35f, 0.45f, 0.45f), new(0.4f, 0f, 1.1f, 0.75f, 0.85f), new(-0.75f, 0f, 1.05f, 0.7f, 0.9f)]);

    public const float JumpSpeed = 8.5f;
    public const float ShoveSpeed = 0.4f;

    /// <summary>How long its body lies dying before it goes: the models' whole death clip.</summary>
    public const float DeathSeconds = 1.6f;

    /// <summary>Farther than this from its target it runs; nearer it walks in, so its blows are readable.</summary>
    public const float RunBeyondBlocks = 3.5f;

    /// <summary>Past this it no longer renews its anger, so somebody who runs far enough is let go.</summary>
    public const float GiveUpBlocks = 26f;

    // --- Swipe: a forepaw's sweep up close (the swipe clip's impact) ---
    public const float SwipeKnockbackSpeed = 8f;
    public const float SwipeKnockbackLift = 3f;

    // --- Slam: it rears up over a target within SlamTriggerReach and comes down with both forepaws on the ground
    // SlamForwardBlocks in front of it (the slam clip, its wind-up SlamWindupFactor times as long; it no longer turns
    // meanwhile). Whoever stands within SlamRadiusBlocks of that point, their feet within SlamHeightBlocks of it, is hit:
    // a step out or a jump at the impact clears it. The first one waits SlamOpeningSeconds ---
    public const float SlamTriggerReach = 3.6f;
    public const float SlamForwardBlocks = 1.7f;
    public const float SlamRadiusBlocks = 2.6f;
    public const float SlamHeightBlocks = 1.2f;
    public const float SlamWindupFactor = 1.25f;
    public const float SlamKnockbackSpeed = 11f;
    public const float SlamKnockbackLift = 6f;
    public const float SlamOpeningSeconds = 2f;

    // --- Foraging: left alone it noses about every ForageMin..MaxSeconds ---
    public const float ForageMinSeconds = 9f;
    public const float ForageMaxSeconds = 22f;

    // --- Looks of the slam (BearEffects; cosmetic, never on a headless server) ---
    public const float EffectRangeBlocks = 40f;
    public const int SlamDustCount = 22;
    public const float SlamDustSpeed = 2.4f;
    public const float SlamShakeStrength = 0.3f;
    public const float SlamShakeNearBlocks = 4f;
    public const float SlamShakeRangeBlocks = 20f;
}
