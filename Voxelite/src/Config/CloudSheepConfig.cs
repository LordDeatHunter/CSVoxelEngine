namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the cloud sheep (<see cref="Entities.Wildlife.Sky.CloudSheep"/>), its shearing
/// (<see cref="Interaction.ShearInteraction"/>) and its herds (<see cref="Simulation.SkyFauna.CloudSheepHerds"/>).
/// </summary>
public static class CloudSheepConfig
{
    // --- Body ---
    public const float Height = 1.3f;
    public const float HalfExtent = 0.42f;
    public const float ShoveSpeed = 1.6f;

    // --- Moving ---
    public const float WalkSpeed = 1.3f;
    public const float RunSpeed = 5.2f;
    public const float JumpSpeed = 8.2f;

    // Running it bounds: every BoundMin..MaxSeconds it leaves the ground at BoundSpeed, unless the ground ends within
    // BoundLookBlocks ahead of it. A calm one hops on the spot now and then (GambolShare of its habits).
    public const float BoundSpeed = 6.4f;
    public const float BoundMinSeconds = 0.15f;
    public const float BoundMaxSeconds = 0.5f;
    public const float BoundLookBlocks = 4f;
    public const float GambolShare = 0.22f;
    public const float HabitMinSeconds = 4f;
    public const float HabitMaxSeconds = 12f;

    // Its wool carries it: it never falls faster than FallSpeed, whatever is under it, and keeps DriftSpeed at most
    // sideways once it has fallen for FloatAfterSeconds
    public const float FallSpeed = 2.4f;
    public const float FloatAfterSeconds = 0.45f;
    public const float DriftSpeed = 0.7f;
    public const float FloatBlendSeconds = 0.35f;

    // --- Fear ---
    // It lifts its head at a galeraptor within RaptorAlertBlocks and runs from one within RaptorFleeBlocks, or from
    // whoever hurt it, for FleeSeconds, veering up to FleeVeerDegrees; a scare takes the herd within PanicBlocks along.
    public const float RaptorAlertBlocks = 32f;
    public const float RaptorFleeBlocks = 18f;
    public const float FleeSeconds = 4.5f;
    public const float FleeVeerDegrees = 35f;
    public const float PanicBlocks = 9f;

    // --- Herd ---
    // Once every HerdCheckSeconds each sheep is told the middle of the others within HerdBlocks, and strolls round it
    public const float HerdBlocks = 22f;
    public const float HerdCheckSeconds = 1f;

    // --- Wool ---
    // Shorn within ShearReachBlocks it gives WoolMin..Max and is bare; the fleece shows again at once, small
    // (WoolSproutScale of its size), and may be shorn again once it is whole, after RegrowSeconds.
    public const float ShearReachBlocks = 3.5f;
    public const int WoolMin = 1;
    public const int WoolMax = 3;
    public const float RegrowSeconds = 420f;
    public const float WoolSproutScale = 0.62f;

    // --- Spawning ---
    // A turn of the sky is a herd's with HerdChance, when no sheep is within CrowdRadiusBlocks of the spot found (the
    // first good one of SpotsPerTurn) and fewer than MaxNearby are round the player. The spot must be meadow with at least RoomShare of the RoomRays x
    // RoomRings columns round it, RoomStepBlocks apart, being ground near its own height.
    public const float HerdChance = 0.55f;
    public const int HerdMin = 3;
    public const int HerdMax = 5;
    public const int HerdSpreadBlocks = 5;
    public const int MaxNearby = 7;
    public const float NearbyRadiusBlocks = 90f;
    public const float CrowdRadiusBlocks = 45f;
    public const float SpawnMinRadiusBlocks = 18f;
    public const float SpawnMaxRadiusBlocks = 64f;
    public const int SpawnTries = 12;
    public const int SpotsPerTurn = 10;
    public const int SpawnSearchHalfHeight = 24;
    public const int SpawnScanDepth = 40;
    public const int RoomRays = 8;
    public const int RoomRings = 3;
    public const int RoomStepBlocks = 4;
    public const int RoomStepHeight = 4;
    public const float RoomShare = 0.7f;
}
