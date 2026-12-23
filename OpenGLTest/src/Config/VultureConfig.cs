namespace VoxelEngine.Config;

/// <summary>
/// Tuning for the vulture (<c>Vulture</c>), the desert's scavenger: its body and soaring flight, what draws it down
/// (carrion, a weakened player), its meal, its wariness, and the stoop it keeps for a player who is badly hurt or
/// who hit it. An easy animal of the desert surface (zone 1 of the progression ladder): one alone is a nuisance to
/// a healthy player and a real threat only to one already near death. Speeds are blocks per second, times seconds,
/// damage hit points.
/// </summary>
public static class VultureConfig
{
    // --- Spawning: the desert by day (WildlifeSpawnRules.All), a wake of GroupMin..Max ---
    public const float SpawnWeight = 0.9f;
    public const int GroupMin = 1;
    public const int GroupMax = 3;

    // --- Body: a block tall standing hunched, three blocks from wing tip to wing tip (the model) ---
    public const float Height = 0.9f;
    public const float HalfExtent = 0.45f;
    public const float ShoveSpeed = 3f;

    // --- Flight: slow and high. It soars HoverMin..MaxBlocks over the ground on set wings, sinking at
    // GlideSinkSpeed (falling under GlideGravity down to it), and beats itself back up with one heavy flap at a
    // time: each sets its climb to FlapBoostSpeed, every FlapMin..MaxSeconds while it is below its height and
    // back to back when more than FlapClimbBlocks under it. It stays up AirMin..MaxSeconds between rests ---
    public const float CruiseSpeed = 5.5f;
    public const float VerticalSpeed = 4.5f;
    public const float Acceleration = 4f;
    public const float HoverMinBlocks = 9f;
    public const float HoverMaxBlocks = 14f;
    public const float MinClearanceBlocks = 0.5f;
    public const float BobBlocks = 0.15f;
    public const float BobHz = 0.3f;
    public const float GlideSinkSpeed = 0.5f;
    public const float GlideGravity = 3f;
    public const float FlapMinSeconds = 2.2f;
    public const float FlapMaxSeconds = 4f;
    public const float FlapBoostSpeed = 3.2f;
    public const float FlapClimbBlocks = 2f;
    public const float AirMinSeconds = 45f;
    public const float AirMaxSeconds = 100f;

    // --- Circling: it wheels round a point (carrion, a weakened player, its own wander point) at
    // CircleRadiusBlocks, steering CircleLeadRadians ahead of where it is on the circle ---
    public const float CircleRadiusBlocks = 7f;
    public const float CircleLeadRadians = 0.8f;

    // --- Carrion: where a mob was killed lies meat for CarrionSeconds (CarrionBites of it). A vulture within
    // CarrionRangeBlocks circles over it for CircleMin..MaxSeconds, comes down LandBesideBlocks from it, hops to
    // within FeedReach at HopSpeed and feeds, a bite at each tear of its feed clip, pausing FeedPauseMin..MaxSeconds
    // between two. One that cannot hop there within HopGiveUpSeconds, or landed farther than HopRangeBlocks, leaves it ---
    public const float CarrionSeconds = 150f;
    public const int CarrionBites = 14;
    public const float CarrionMergeBlocks = 2.5f;
    public const float CarrionRangeBlocks = 48f;
    public const float CircleMinSeconds = 6f;
    public const float CircleMaxSeconds = 12f;
    public const float LandBesideBlocks = 1.6f;
    public const float FeedReach = 1.5f;
    public const float HopSpeed = 2.4f;
    public const float HopRangeBlocks = 9f;
    public const float HopGiveUpSeconds = 9f;
    public const float FeedPauseMinSeconds = 0.4f;
    public const float FeedPauseMaxSeconds = 1.4f;

    // --- Players: one at or under WatchHealthFraction of its health within WatchRangeBlocks is circled over; one at
    // or under DiveHealthFraction is prey. A healthy one is left alone, and coming within ShyRangeBlocks of a
    // vulture on the ground sends it up for WarySeconds ---
    public const float WatchHealthFraction = 0.5f;
    public const float WatchRangeBlocks = 40f;
    public const float DiveHealthFraction = 0.25f;
    public const float PreyRangeBlocks = 26f;
    public const float ShyRangeBlocks = 3.5f;
    public const float WarySeconds = 8f;

    // --- Fighting: hit, it is angry for AngerSeconds at whoever is within AngerRangeBlocks. Over its prey it
    // wheels until its strike is due (every StrikeMin..MaxSeconds), then stoops from within DiveRangeBlocks
    // (horizontally, with a clear line) at DiveSpeedFactor of its flight, for at most DiveMaxSeconds; within
    // RakeTriggerBlocks of the chest it throws its feet in (the rake clip) and whoever is within RakeReach at the
    // impact takes RakeDamage. On the ground it pecks an ankle within PeckReach for PeckDamage ---
    public const float AngerSeconds = 14f;
    public const float AngerRangeBlocks = 20f;
    public const float StrikeMinSeconds = 3.5f;
    public const float StrikeMaxSeconds = 6f;
    public const float DiveRangeBlocks = 12f;
    public const float DiveSpeedFactor = 2.4f;
    public const float DiveMaxSeconds = 3.5f;
    public const float RakeTriggerBlocks = 2.2f;
    public const float RakeReach = 2f;
    public const int RakeDamage = 8;
    public const float RakeKnockbackSpeed = 4f;
    public const float RakeKnockbackLift = 2f;
    public const float PeckReach = 1.5f;
    public const int PeckDamage = 4;
    public const float PeckKnockbackSpeed = 1.5f;
}
