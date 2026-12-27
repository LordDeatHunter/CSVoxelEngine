namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the sky manta (<see cref="Entities.Wildlife.Sky.SkyManta"/>) and of the groups the sky's spawner puts
/// between the islands (<see cref="Simulation.SkyFauna.SkyMantaSpawns"/>).
/// </summary>
public static class SkyMantaConfig
{
    // --- Body ---
    // The box is the body between the wings: the wings (about 10 blocks across) are drawn, not solid.
    public const float Height = 1.1f;
    public const float HalfExtent = 1.1f;
    public const float ShoveSpeed = 0.2f;

    // --- Flight ---
    public const float CruiseSpeed = 4.2f;
    public const float VerticalSpeed = 1.8f;
    public const float Acceleration = 1.4f;
    public const float HoverMinBlocks = 6f;
    public const float HoverMaxBlocks = 16f;
    public const float MinClearanceBlocks = 3f;

    // It flies the way its nose points and no other: its heading comes round at TurnGain of what is missing, at most
    // MaxTurnRate radians a second, a turn building up and dying down at TurnEaseRate, and its speed is always along it.
    // Something solid within LookBlocks ahead, looked for every LookStepBlocks with WingRoomBlocks to the sides, turns it, and slows it the
    // nearer it is.
    public const float TurnGain = 1.2f;
    public const float MaxTurnRate = 0.65f;
    public const float TurnEaseRate = 2.5f;
    public const float LookBlocks = 15f;
    public const float LookStepBlocks = 2.5f;
    public const float WingRoomBlocks = 2.5f;
    // It circles a point CircleRadiusMin..MaxBlocks away by steering for the spot CircleLeadRadians further round, rising
    // and sinking by CircleWaveBlocks once every CircleWaveSeconds. A mate's circle lies MateRadiusStep outside and
    // MateHeightStep over the one before it and MateLagRadians behind, and everybody goes round at the same rate, so a
    // group keeps its shape; SpeedSpread is how far one's own pace may stray from that.
    public const float CircleRadiusMinBlocks = 20f;
    public const float CircleRadiusMaxBlocks = 27f;
    public const float CircleLeadRadians = 0.45f;
    public const float CircleWaveBlocks = 2.5f;
    public const float CircleWaveSeconds = 34f;
    public const float MateRadiusStepBlocks = 5f;
    public const float MateHeightStepBlocks = 3.5f;
    public const float MateLagRadians = 0.55f;
    public const float SpeedSpread = 0.03f;

    // It beats its wings for BeatMin..MaxSeconds, then holds them out for GlideMin..MaxSeconds; every
    // RollMin..MaxSeconds it turns over once in the air.
    public const float BeatMinSeconds = 10f;
    public const float BeatMaxSeconds = 18f;
    public const float GlideMinSeconds = 6f;
    public const float GlideMaxSeconds = 12f;
    public const float GaitBlendSeconds = 0.9f;
    public const float RollMinSeconds = 45f;
    public const float RollMaxSeconds = 110f;

    // The bank into a turn, from the rate it turns at (radians of bank per radian a second)
    public const float BankPerTurnRate = 2.2f;
    public const float MaxBankRadians = 0.62f;
    public const float BankRate = 4f;

    // Hit, it leaves: it drifts straight off and up for AwaySeconds at AwaySpeedFactor of its pace, then circles there
    public const float AwaySeconds = 14f;
    public const float AwaySpeedFactor = 1.6f;
    public const float AwayRiseBlocks = 8f;

    // --- Lured, tamed and ridden ---
    // Food within LureNoticeBlocks calls a wild one off its circle. Wary, it holds WaryHoldBlocks from the holder and
    // WaryRiseBlocks over their feet, its nose weaving WaryWeaveRadians to either side of them, and takes a new place once
    // they are nearer than WaryNearBlocks or further than WaryFarBlocks; then, hungry, it comes in (TamingConfig has the
    // stages' times). Rushed, it is off as from a blow, for SpookAwaySeconds.
    public const float LureNoticeBlocks = 48f;
    public const float SpookAwaySeconds = 4f;
    public const float WaryHoldBlocks = 12f;
    public const float WaryNearBlocks = 7f;
    public const float WaryFarBlocks = 20f;
    public const float WaryRiseBlocks = 3f;
    public const float WaryWeaveRadians = 0.3f;
    public const float WaryWeaveSeconds = 9f;
    public const float WaryPace = 0.8f;
    public const float HungryPace = 1.5f;
    // The circle it takes up again when the food is put away lies this much higher
    public const float LeaveLureRiseBlocks = 8f;

    // Beside somebody it hovers HoverBesideBlocks from them with its middle HoverRiseBlocks over their feet, so its horns
    // and wings stay clear of them and they reach it, and keeps that place while they are HoverNear..FarBlocks from it. Mates
    // take places MateHoverRadians apart.
    public const float HoverBesideBlocks = 4.3f;
    public const float HoverRiseBlocks = 1.9f;
    public const float HoverNearBlocks = 1.5f;
    public const float HoverFarBlocks = 5.2f;
    public const float HoverRetrySeconds = 1f;
    public const float MateHoverRadians = 2.1f;
    // It comes in from ApproachRiseBlocks higher while it is still ApproachBlocks away
    public const float ApproachBlocks = 10f;
    public const float ApproachRiseBlocks = 3f;

    // Toward a place to hover at it brakes over BrakeBlocks, is there within ArriveBlocks and sets off again once it is
    // DriftBlocks off it, climbing at most HoverClimbSpeed. Nearer than TightBlocks it passes where only its body fits, and
    // never slows under TightPace for want of room.
    public const float BrakeBlocks = 6f;
    public const float ArriveBlocks = 0.6f;
    public const float DriftBlocks = 1.8f;
    public const float HoverClimbSpeed = 3f;
    public const float TightBlocks = 8f;
    public const float TightRoomBlocks = 0.3f;
    public const float TightPace = 0.25f;

    // Told to stay it comes down to HoverRiseBlocks over ground within StayGroundBlocks, else it stays at its height.
    // Following, it circles FollowRiseBlocks over its owner at FollowRadiusBlocks, up to FollowMaxPace times as fast to
    // catch up with one FollowFarBlocks away, and keeps FollowClearanceBlocks over the ground. An owner who crouches or
    // holds its food or a saddle calls it down beside them for CalledSeconds, and it waits WaitSeconds after a ride.
    public const float StayGroundBlocks = 8f;
    public const float FollowRadiusBlocks = 14f;
    public const float FollowRiseBlocks = 9f;
    public const float FollowLeadRadians = 0.6f;
    public const float FollowFarBlocks = 45f;
    public const float FollowMaxPace = 3.2f;
    public const float FollowClearanceBlocks = 5f;
    public const float CalledSeconds = 12f;
    public const float WaitSeconds = 20f;

    // Faster than FastGait, and until it is slower than FastGaitFall, its wingbeats are timed for FastGaitSpeed. Ridden it
    // holds its wings out once it is faster than RideGlideSpeed and not climbing over RideBeatClimb, with RideBeatSeconds of
    // beating between, and banks RideBankPerTurnRate.
    public const float FastGait = 7f;
    public const float FastGaitFall = 5.5f;
    public const float FastGaitSpeed = 12f;
    public const float RideGlideSpeed = 9f;
    public const float RideBeatClimb = 0.8f;
    public const float RideBeatSeconds = 3f;
    public const float RideBankPerTurnRate = 0.65f;
    public const float MaxPitchRadians = 0.55f;

    // --- Spawning ---
    // A group of GroupMin..Max comes when fewer than FewNearby mantas are within CrowdRadiusBlocks of the player: its
    // circle's middle lies in the ring SpawnMin..MaxRadiusBlocks round them, SpawnDrop under to SpawnRise over their
    // feet, and the whole circle is open air (checked at CircleSamples spots, ClearanceBlocks to every side).
    public const int GroupMin = 2;
    public const int GroupMax = 3;
    public const int FewNearby = 2;
    public const float CrowdRadiusBlocks = 100f;
    public const float SpawnMinRadiusBlocks = 34f;
    public const float SpawnMaxRadiusBlocks = 62f;
    public const int SpawnDropBlocks = 8;
    public const int SpawnRiseBlocks = 30;
    public const int SpawnTries = 14;
    public const int CircleSamples = 20;
    public const int ClearanceBlocks = 5;
}
