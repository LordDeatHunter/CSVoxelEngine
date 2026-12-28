namespace VoxelEngine.Config;

/// <summary>
/// Tuning for the pterodactyl (<c>Pterodactyl</c>): the wide circles it glides under the ceiling, the ledges it rests on, and
/// the dive it only makes where its wings have room all the way down and out again. Speeds are blocks per second, times
/// seconds, damage hit points.
/// </summary>
public static class PterodactylConfig
{
    // --- Body: the trunk alone meets blocks as a box; the wings reach WingHalfSpan to either side and are kept out of the
    // rock by the room it asks for before it flies anywhere (WingRoom) ---
    public const float Height = 1.1f;
    public const float HalfExtent = 0.6f;
    public const float WingHalfSpan = 2.5f;
    public const float ShoveSpeed = 4f;
    public const float DeathSeconds = 2.2f;

    // --- Flight ---
    public const float CruiseSpeed = 7f;
    public const float VerticalSpeed = 4.5f;
    public const float Acceleration = 5f;
    public const float HoverMinBlocks = 11f;
    public const float HoverMaxBlocks = 17f;
    public const float MinClearanceBlocks = 0.6f;
    public const float BobBlocks = 0.2f;
    public const float BobHz = 0.25f;
    public const float FlapMinSeconds = 4f;
    public const float FlapMaxSeconds = 9f;

    // --- Its circle: up to CircleTries rings of CircleMin..MaxRadius round points within CircleWanderBlocks, each flown only
    // if CirclePoints places along it and the way there have room for the wings. It keeps CeilingRoomBlocks under the rock,
    // looks at the arc ahead every CircleCheckSeconds and moves on after CircleMin..MaxSeconds ---
    public const int CircleTries = 8;
    public const int CirclePoints = 12;
    public const float CircleMinRadius = 6f;
    public const float CircleMaxRadius = 13f;
    public const float CircleWanderBlocks = 12f;
    public const float CircleLeadRadians = 0.6f;
    public const float CircleCheckSeconds = 0.6f;
    public const float CircleMinSeconds = 25f;
    public const float CircleMaxSeconds = 50f;
    public const float CeilingRoomBlocks = 4f;
    public const float ColumnProbeBlocks = 48f;
    public const float LowestCircleBlocks = 5f;

    // --- Rest: AirMin..MaxSeconds aloft, then the nearest ledge, pillar or tree top within LedgeRangeBlocks that stands
    // LedgeDropBlocks over the ground beside it, with LedgeRoomBlocks of air over it (LedgeSamples columns looked at). With
    // none it stays up another StayUpSeconds. It comes in from LedgeApproachBlocks above ---
    public const float AirMinSeconds = 35f;
    public const float AirMaxSeconds = 80f;
    public const float PerchMinSeconds = 14f;
    public const float PerchMaxSeconds = 32f;
    public const float LedgeRangeBlocks = 26f;
    public const float LedgeDropBlocks = 4f;
    public const float LedgeRoomBlocks = 5f;
    public const int LedgeSamples = 120;
    public const float LedgeApproachBlocks = 3f;
    public const float StayUpSeconds = 12f;
    public const float IdleCallMinSeconds = 12f;
    public const float IdleCallMaxSeconds = 30f;

    // --- The dive: at a player within DiveRangeBlocks across and at least DiveMinDropBlocks below, every
    // DiveMin..MaxSeconds. It needs the whole way clear, down to the player and out again (PullUpBlocks on and PullUpRise
    // up); one with something in the way is tried again after DiveRetrySeconds, one that meets something is given up. The
    // strike starts StrikeLeadBlocks short of the player ---
    public const float NoticeRangeBlocks = 30f;
    public const float DiveRangeBlocks = 22f;
    public const float DiveMinDropBlocks = 4f;
    public const float DiveMinSeconds = 5f;
    public const float DiveMaxSeconds = 9f;
    public const float DiveRetrySeconds = 1.2f;
    public const float DiveMaxFlightSeconds = 3.5f;
    public const float DiveSpeed = 16f;
    public const float DiveSteerRate = 5f;
    public const float DiveLookAheadSeconds = 0.3f;
    public const float StrikeLeadBlocks = 3.6f;
    public const float StrikeReach = 2.8f;
    public const int StrikeDamage = 34;
    public const float StrikeKnockbackSpeed = 9f;
    public const float StrikeKnockbackLift = 5f;
    public const float PullUpSeconds = 1.2f;
    public const float PullUpSpeed = 11f;
    public const float PullUpClimb = 7f;
    public const float PullUpBlocks = 9f;
    public const float PullUpRise = 6f;
}
