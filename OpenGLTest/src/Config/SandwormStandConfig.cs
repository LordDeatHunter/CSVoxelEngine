namespace VoxelEngine.Config;

/// <summary>
/// The tuning of the sandworm's stand (docs/agents/tower-and-bosses.md "Sandworm"): the while it stands in the sand like a
/// column, its plates open, and fights from there, which is when a player gets at it; and of the rhythm of the hunt
/// between two stands. Distances are blocks, speeds blocks per second, angles degrees.
/// </summary>
public static class SandwormStandConfig
{
    // --- When ---

    /// <summary>The first stand comes this long into the hunt, and the next one so long after the last, calm and at its most
    /// furious; every breach on the way brings it BreachHasteSeconds nearer. It starts at a target within MaxRange.</summary>
    public const float FirstSeconds = 18f;
    public const float EverySeconds = 24f;
    public const float EveryMinSeconds = 17f;
    public const float BreachHasteSeconds = 3f;
    public const float MaxRange = 40f;

    /// <summary>It swims to OffBlocks from its target before it rises, for ApproachSeconds at the longest, and comes up within
    /// ApproachNearBlocks of that spot.</summary>
    public const float OffBlocks = 7.5f;
    public const float ApproachSeconds = 3.5f;
    public const float ApproachNearBlocks = 1.2f;

    // --- The column ---

    /// <summary>The sand churns over the marked spot for ChurnSeconds, then the column shoots up; the first attack starts at
    /// RiseSeconds at the earliest.</summary>
    public const float ChurnSeconds = 0.9f;
    public const float RiseSeconds = 1.7f;
    public const float MarkRadius = 2.4f;

    /// <summary>The head's height as it stands and sways, how far and how fast it sways, and how fast it turns after its
    /// target.</summary>
    public const float Height = 7.4f;
    public const float SwayBlocks = 0.9f;
    public const float SwaySeconds = 3.1f;
    public const float TurnDegreesPerSecond = 130f;

    /// <summary>The pause before each attack, calm and at its most furious: the time to hit it without watching for
    /// anything.</summary>
    public const float PauseSeconds = 1.3f;
    public const float PauseMinSeconds = 0.8f;

    /// <summary>Attacks a stand, calm and enraged.</summary>
    public const int Attacks = 2;
    public const int AttacksEnraged = 3;

    // --- What a blow does to it ---

    /// <summary>A blow's damage anywhere on the standing worm, its plates open, and on one that lies dazed or reels.</summary>
    public const float OpenDamageFactor = 1.25f;
    public const float DazedDamageFactor = 1.5f;

    /// <summary>How far the plates lift off the flesh, how far of that while it stands, and how fast they move.</summary>
    public const float PlateDegrees = 44f;
    public const float PlatesStanding = 0.6f;
    public const float PlateEaseRate = 6f;

    /// <summary>The flush of the bare flesh (sRGB), how strongly it is mixed in, and its slow beat.</summary>
    public static readonly System.Numerics.Vector3 FleshColor = new(0.86f, 0.38f, 0.24f);
    public const float FleshTint = 0.13f;
    public const float FleshBeat = 0.07f;
    public const float FleshBeatSeconds = 0.9f;

    /// <summary>Losing this share of its health in one stand makes it reel for ReelSeconds, and then the stand is
    /// over.</summary>
    public const float ReelShare = 0.15f;
    public const float ReelSeconds = 2.6f;

    // --- The venom spew ---

    /// <summary>It rears back and swells for SpewWindupSeconds (its aim fixed for the last SpewLockSeconds), then a stream of
    /// venom pours out for SpewSeconds, a gob every SpewEverySeconds, that follows its target round at SpewTurn degrees a
    /// second and out and in at SpewReachSpeed: slower than somebody who circles close by, faster than one who circles far
    /// off.</summary>
    public const float SpewWindupSeconds = 1.15f;
    public const float SpewLockSeconds = 0.35f;
    public const float SpewSeconds = 2f;
    public const float SpewRecoverSeconds = 0.35f;
    public const float SpewEverySeconds = 0.1f;
    public const float SpewTurnDegreesPerSecond = 34f;
    public const float SpewTurnMaxDegreesPerSecond = 46f;
    public const float SpewReachSpeed = 7f;
    public const float SpewMinReach = 3.5f;
    public const float SpewMaxReach = 13f;
    public const float SpewScatterBlocks = 0.45f;
    public const float SpewSpeed = 21f;
    public const float SpewMinFlightSeconds = 0.3f;

    /// <summary>The half angle of the mark that shows where the stream will start.</summary>
    public const float SpewMarkDegrees = 9f;

    /// <summary>A gob's damage, at most once a target every SpewHitSeconds, and the share of the poison's time it
    /// leaves.</summary>
    public const int SpewDamage = 8;
    public const float SpewHitSeconds = 0.4f;
    public const float SpewPoisonScale = 0.4f;

    // --- The long lob, for a target out of the stream's reach ---

    /// <summary>Past this distance the venom is lobbed: after LobWindupSeconds a glob every LobEverySeconds at the marked
    /// spots, LobSpreadBlocks apart across its line, each in the air for as long as LobSpeed asks but at least
    /// LobMinFlightSeconds and at most LobMaxFlightSeconds. A burst hurts everybody within LobRadius.</summary>
    public const float LobFromBlocks = 13f;
    public const float LobMaxRange = 60f;
    public const float LobWindupSeconds = 1f;
    public const float LobEverySeconds = 0.4f;
    public const int LobGlobs = 3;
    public const int LobGlobsEnraged = 4;
    public const float LobSpreadBlocks = 4.2f;
    public const float LobLeadSeconds = 1.1f;
    public const float LobSpeed = 19f;
    public const float LobMinFlightSeconds = 1f;
    public const float LobMaxFlightSeconds = 2.2f;
    public const float LobRadius = 2.4f;
    public const float LobHeight = 2.5f;
    public const int LobDamage = 30;
    public const float LobPoisonScale = 0.6f;

    // --- The pools the venom leaves ---

    /// <summary>A pool poisons whoever stands in it, again every PoolTickSeconds for PoolPoisonScale of the poison's time. A gob
    /// leaves one only PoolApartBlocks from the others; there are at most Pools.</summary>
    public const float PoolRadius = 1.7f;
    public const float PoolHeight = 1f;
    public const float PoolSeconds = 6f;
    public const float PoolTickSeconds = 0.5f;
    public const float PoolPoisonScale = 0.25f;
    public const float PoolApartBlocks = 1.7f;
    public const int Pools = 12;

    // --- The brood ---

    /// <summary>It gulps for BroodWindupSeconds, then retches a giant scarab every BroodEverySeconds onto the marked spots,
    /// BroodReach blocks before it and BroodFanDegrees apart; each is in the air BroodFlightSeconds.</summary>
    public const float BroodWindupSeconds = 1.3f;
    public const float BroodEverySeconds = 0.3f;
    public const int BroodScarabs = 4;
    public const float BroodRecoverSeconds = 0.5f;
    public const float BroodReach = 4.5f;
    public const float BroodFanDegrees = 34f;
    public const float BroodFlightSeconds = 0.55f;
    public const float BroodMarkRadius = 0.9f;

    // --- The bow ---

    /// <summary>It rears to its full height for BowWindupSeconds, turning after its target until BowLockSeconds before the end,
    /// then its whole length comes down along the marked strip in BowFallSeconds: a heavy blow, which only a raised shield turns,
    /// to everybody on the strip. It lies there dazed for DazedSeconds (DazedMinSeconds enraged). It bows only at a target within
    /// BowMaxRange.</summary>
    public const float BowWindupSeconds = 1.35f;
    public const float BowLockSeconds = 0.6f;
    public const float BowFallSeconds = 0.28f;
    public const float BowLength = 12.4f;
    public const float BowHalfWidth = 1.9f;
    public const float BowHeight = 3f;
    public const int BowDamage = 50;
    public const float BowKnockback = 8f;
    public const float BowMaxRange = 13f;
    public const float DazedSeconds = 2.8f;
    public const float DazedMinSeconds = 2.1f;

    // --- The end ---

    /// <summary>It shudders for ShudderSeconds, then draws in and is gone at SinkSeconds.</summary>
    public const float ShudderSeconds = 0.8f;
    public const float SinkSeconds = 1.4f;

    // --- The rhythm of the hunt between two stands ---

    /// <summary>After this many blows in a row (breaches and set pieces) the worm swims a wide circle for a moment before the
    /// next: calm, and enraged.</summary>
    public const int PressureMoves = 2;
    public const int PressureMovesEnraged = 4;
    public const float BreatherSeconds = 2.4f;
    public const float BreatherEnragedSeconds = 1.1f;
    public const float BreatherRadius = 11f;

    /// <summary>The hush before a breach: under the marked spot the quake stops for this long, calm and at its most
    /// furious.</summary>
    public const float HushSeconds = 0.5f;
    public const float HushMinSeconds = 0.3f;
    public const float BreachMarkRadius = 2.4f;

    /// <summary>How near the surface (<c>SandwormBrain.Telegraph</c>) a dig is when the spot of its breach is marked.</summary>
    public const float BreachMarkFrom = 0.82f;
}
