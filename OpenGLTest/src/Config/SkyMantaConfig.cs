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
