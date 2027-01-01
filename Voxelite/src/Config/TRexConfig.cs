using System.Numerics;

namespace VoxelEngine.Config;

/// <summary>
/// Tuning for the T-rex (<c>TRex</c>), the underground jungle's miniboss: how lightly it sleeps, how it moves, each of its
/// blows, what a player out of its reach gets, and its rage. Speeds are blocks per second, times seconds, damage hit points.
/// Points and reaches are measured from its feet, ahead the way it faces.
/// </summary>
public static class TRexConfig
{
    // --- Body: six blocks high and twelve long as drawn; blocks stop this smaller box, so a cave's floor holds it ---
    public const float Height = 4.2f;
    public const float HalfExtent = 1.3f;
    public const float HealthbarAboveCenter = 4.3f;
    public const float JumpSpeed = 9f;
    public const float DeathSeconds = 5.5f;

    // --- When one comes (MinibossOdds): every dinosaur a player killed since the last one came raises the chance that a
    // dinosaur spawn is a T-rex; half of the cap after OddsHalfKills kills. It wants SpawnHalfWidthBlocks of open floor to
    // every side with SpawnHeightBlocks of air, looked for within SpawnShiftBlocks of where the others would have come ---
    public const float OddsCap = 0.4f;
    public const float OddsHalfKills = 10f;
    public const float SpawnHalfWidthBlocks = 4.2f;
    public const float SpawnHeightBlocks = 6f;
    public const int SpawnShiftBlocks = 10;
    public const int SpawnTries = 24;

    // --- Its sleep: a gauge that whoever is near fills a second at these rates, a noise at once by up to NoiseUnrest (less
    // the farther off), and quiet empties. At StirAt an eye opens and it stirs; full, and StirWarnSeconds after that, it is
    // up. Ranges are from the nearest part of its body; somebody faster than LoudSpeed runs ---
    public const float WalkRangeBlocks = 5.5f;
    public const float WalkUnrest = 0.45f;
    public const float RunRangeBlocks = 15f;
    public const float RunUnrest = 0.6f;
    public const float LoudSpeed = 9.5f;
    public const float SneakRangeBlocks = 1.3f;
    public const float SneakUnrest = 0.25f;
    public const float StillRangeBlocks = 3f;
    public const float StillUnrest = 0.2f;
    public const float StillSpeed = 0.6f;
    public const float NoiseUnrest = 0.7f;
    public const float CalmPerSecond = 0.1f;
    public const float StirAt = 0.5f;
    public const float StirWarnSeconds = 1.8f;
    public const float SnoreEverySeconds = 9f;

    // How far each noise carries to a sleeping one: a block broken, a blow struck, a blast
    public const float BreakNoiseBlocks = 13f;
    public const float FightNoiseBlocks = 18f;
    public const float BlastNoiseBlocks = 60f;

    // --- Its pace and the speeds its clips are drawn at. It outruns a sprint, but swings round slowly: radians a second
    // walking, running, in the middle of a blow (a walk round it is followed, a run is not) and lowering its head for a charge ---
    public const float WalkSpeed = 3.2f;
    public const float WalkClipSpeed = 2.69f;
    public const float RunSpeed = 12.4f;
    public const float RunClipSpeed = 10.07f;
    public const float ChargeSpeed = 16.5f;
    public const float ChargeClipSpeed = 16.13f;
    public const float LungeSpeed = 7.5f;
    public const float WalkTurnRate = 2.3f;
    public const float RunTurnRate = 1.5f;
    public const float BlowTurnRate = 1.3f;
    public const float WindupTurnRate = 1.6f;

    /// <summary>How far ahead of whoever walks round it the jaws are held, in seconds of their way: walking on they meet the
    /// bite, turning back they slip it.</summary>
    public const float BiteLeadSeconds = 0.35f;
    public const float RunBeyondBlocks = 8.5f;
    public const float StandoffBlocks = 4.4f;

    // --- Its interest: it hunts whoever it notices within NoticeRangeBlocks (AngerRangeBlocks once hurt), for AngerSeconds
    // past the last blow; alone for RestAfterSeconds it goes back to where it slept, at most HomeSeconds long, and lies down.
    // Leaving or asleep it mends HealShare of its health a second ---
    public const float NoticeRangeBlocks = 30f;
    public const float AngerRangeBlocks = 52f;
    public const float AngerSeconds = 20f;
    public const float RestAfterSeconds = 9f;
    public const float HomeSeconds = 14f;
    public const float HomeArriveBlocks = 3f;
    public const float HealShare = 0.03f;

    // --- Between two blows it only walks and turns for this long, the opening for its opponent ---
    public const float PauseSeconds = 0.75f;

    // --- The bite: everybody before its jaws, from the ground to a ledge over its head ---
    public const int BiteDamage = 46;
    public const float BiteCooldownSeconds = 2f;
    public const float BiteNearBlocks = 2.4f;
    public const float BiteFarBlocks = 7.1f;
    public const float BiteHalfWidthBlocks = 1.7f;
    public const float BiteHighBlocks = 4.8f;
    public const float LowBlocks = 1.6f;
    public const float BiteKnockbackSpeed = 11f;
    public const float BiteKnockbackLift = 4f;
    // A blow of the jaws begun this much farther off is lunged into, no nearer than LungeStopBlocks
    public const float LungeBlocks = 2.6f;
    public const float LungeStopBlocks = 4.8f;

    // --- The grab: a narrower bite that a shield, a dodge or a step aside avoids. Whoever it catches is shaken for
    // GripSeconds and thrown; it lets go when it is hurt for GripBreakShare of its health meanwhile (and staggers), when they
    // dodge, or when something keeps them GripSlackBlocks from its jaws ---
    public const int GrabDamage = 14;
    public const int ShakeDamage = 7;
    public const int ThrowDamage = 14;
    public const float GrabCooldownSeconds = 13f;
    public const float GrabNearBlocks = 3f;
    public const float GrabFarBlocks = 6.9f;
    public const float GrabHalfWidthBlocks = 1.35f;
    public const float GrabHighBlocks = 2.6f;
    public const float GripSeconds = 2f;
    public const float GripBreakShare = 0.05f;
    public const float GripSlackBlocks = 3.4f;
    public const float GripSlackSeconds = 0.35f;
    public const float GripPullSeconds = 0.08f;
    public const float GripPullPerBlock = 9f;
    public const float GripPullMaxSpeed = 15f;
    public const float GripLiftPerBlock = 6f;
    public const float GripLiftMaxSpeed = 7f;
    public const float ShakeEverySeconds = 0.52f;
    public const float ThrowKnockbackSpeed = 17f;
    public const float ThrowKnockbackLift = 9f;

    // --- The tail, for whoever stands behind it ---
    public const int TailDamage = 34;
    public const float TailCooldownSeconds = 4f;
    public const float TailReachBlocks = 6.9f;
    public const float TailHighBlocks = 3.4f;
    public const float TailKnockbackSpeed = 16f;
    public const float TailKnockbackLift = 6f;

    // --- The stomp, for whoever stands at its feet: a ring over the ground that a jump clears ---
    public const int StompDamage = 32;
    public const float StompCooldownSeconds = 5f;
    public const float StompTriggerBlocks = 3.6f;
    public const float StompRadiusBlocks = 4.6f;
    public const float StompHeightBlocks = 1.2f;
    public const float StompAheadBlocks = 1.2f;
    public const float StompKnockbackSpeed = 9f;
    public const float StompKnockbackLift = 8f;

    // --- The roar: no wound, but whoever hears it near staggers (the slowness effect for this share of its time) ---
    public const float RoarCooldownSeconds = 19f;
    public const float RoarRadiusBlocks = 11f;
    public const float RoarNearBlocks = 5f;
    public const float RoarStaggerShare = 0.6f;
    public const float RoarShoveSpeed = 7f;

    // --- The charge: from ChargeMin..MaxRangeBlocks, after the windup, a straight line for at most ChargeSeconds and
    // ChargePastBlocks past its mark, which is ChargeLead of the way to where a runner will be. Rock in its way ends it in a
    // daze, in which every blow counts DazedDamageFactor ---
    public const int ChargeDamage = 52;
    public const float ChargeCooldownSeconds = 10f;
    public const float ChargeMinRangeBlocks = 9f;
    public const float ChargeMaxRangeBlocks = 26f;
    public const float ChargeSeconds = 2.4f;
    public const float ChargePastBlocks = 5f;
    public const float ChargeLead = 0.85f;
    public const float ChargeStallGraceSeconds = 0.5f;
    public const float ChargeStallShare = 0.35f;
    public const float ChargeKnockbackSpeed = 18f;
    public const float ChargeKnockbackLift = 8f;
    public const float ChargeAheadBlocks = 3.4f;
    public const float ChargeHalfExtent = 1.4f;
    public const float DazedDamageFactor = 1.3f;
    public const float CrashAheadBlocks = 3.4f;
    public const float CrashLowBlocks = 1.5f;
    public const float CrashHighBlocks = 2.6f;
    public const float CrashHalfWidthBlocks = 0.9f;

    // --- Somebody out of its reach: after BaffledSeconds of getting no nearer it rams the rock before it (RamReachBlocks),
    // which knocks stones off the ceiling over them and jolts whoever stands by the wall. After RamLimit of those it gives up,
    // walks off and mends ---
    public const float BaffledSeconds = 2.4f;
    public const float BaffledSpeed = 1.6f;
    public const float RamCooldownSeconds = 2.2f;
    public const float RamReachBlocks = 5f;
    public const int RamLimit = 4;
    public const float LeaveSeconds = 10f;
    public const int RamJoltDamage = 12;
    public const float RamJoltRadiusBlocks = 5.5f;
    public const float RamJoltHeightBlocks = 14f;
    public const float RamJoltSpeed = 10f;
    public const float RamJoltLift = 5f;

    // --- The stones it shakes loose: over everybody within RockRangeBlocks, RocksPerRam about each, from a ceiling at most
    // RockCeilingBlocks up ---
    public const int RockDamage = 22;
    public const int RocksPerRam = 5;
    public const int RocksPerCrash = 2;
    public const float RockRangeBlocks = 22f;
    public const float RockSpreadBlocks = 2.6f;
    public const int RockCeilingBlocks = 30;
    public const float RockStartSpeed = 2f;
    public const float RockTouchHalfExtent = 0.45f;
    public const float RockKnockbackSpeed = 4f;

    // --- Its rage, below this share of its health: faster feet, shorter waits, harder blows ---
    public const float RageShare = 0.35f;
    public const float RageHaste = 1.5f;
    public const float RageSpeedFactor = 1.08f;
    public const float RageDamageFactor = 1.15f;

    // --- What it walks through: leaves, and tree wood up to this many pixels thick that nobody placed. Every
    // TrampleEverySeconds, at most TrampleCells at a time, TrampleAheadBlocks before its box and TrampleMarginBlocks round it ---
    public const int TrampleMaxDiameterPx = 9;
    public const float TrampleEverySeconds = 0.1f;
    public const int TrampleCells = 14;
    public const float TrampleAheadBlocks = 1.3f;
    public const float TrampleMarginBlocks = 0.35f;

    // --- Other dinosaurs keep this far from it ---
    public const float DreadRangeBlocks = 26f;

    // --- What is seen and felt of it, from EffectRangeBlocks: a step every so many blocks of ground, and the shake of each
    // show at its middle, falling off to nothing at ShakeRangeBlocks ---
    public const float EffectRangeBlocks = 70f;
    public const float WalkStrideBlocks = 2f;
    public const float RunStrideBlocks = 4f;
    public const float ShakeNearBlocks = 4f;
    public const float ShakeRangeBlocks = 28f;
    public const float StepShake = 0.13f;
    public const float RunStepShake = 0.2f;
    public const float RoarShake = 0.4f;
    public const float BlowShake = 0.3f;
    public const float StompShake = 0.55f;
    public const float ThudShake = 0.6f;
    public const int StepDustCount = 7;
    public const int StompDustCount = 34;
    public const int ThudDustCount = 60;
    public const int BreathCount = 9;
    public const float RageBreathEverySeconds = 1.1f;
    // The breath of its roar: a faint warm gray, never white
    public static readonly Vector3 BreathColor = new(0.42f, 0.4f, 0.34f);
}
