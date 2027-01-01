namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the forest ent, the surface boss that sleeps as an oak (<c>WorldGen/Ents</c>, <c>Entities/Ents</c>,
/// <c>Simulation/Ents</c>): where one stands, its body, its fight's pace and each attack's reach. An array of two values
/// is its calm and its raging pace. Its damages (<c>EntBlows</c>) are tuned for the kit of zone 2 of
/// the progression ladder (copper-tier gear), a little under the Skeleton King's. Lengths are blocks.
/// </summary>
public static class ForestEntConfig
{
    /// <summary>Whether ents stand in new forests (<c>VOXEL_WORLDGEN_OFF=ForestEnts</c> switches them off).</summary>
    public static readonly bool Enabled = WorldgenSwitches.IsOn("ForestEnts");

    // --- Where they stand (EntSites): one hashed candidate per cell of CellBlocks, which tries SiteAttempts columns and
    // keeps the first that fits; a cell whose column lies in the forest holds one with ForestChance ---
    public const int CellBlocks = 224;
    public const int SiteAttempts = 10;
    public const float ForestChance = 0.8f;

    /// <summary>The most open forest one stands in, 0 (thick) to 1 (a glade).</summary>
    public const float MaxOpenness = 0.4f;

    /// <summary>No ent stands nearer the world's spawn than this.</summary>
    public const int SpawnClearRadius = 96;

    /// <summary>Every sampled column this far round one lies within <see cref="MaxStep"/> of its ground and is dry: room to
    /// step out and fight.</summary>
    public const int LevelRadius = 8;
    public const int MaxStep = 2;
    public const int SampleStep = 2;

    /// <summary>No worldgen tree, fallen log or boulder stands nearer one than this: its crown closes the gap.</summary>
    public const int TreeClearRadius = 5;

    /// <summary>How high the crown of the oak it passes for may reach over its ground.</summary>
    public const int CrownTop = 15;

    public const int SiteCacheCapacity = 96;
    public const int SiteCacheGenerations = 4;

    /// <summary>How many cells out <c>/locate ent</c> searches, and how far beside the tree its teleport lands.</summary>
    public const int LocateRings = 12;
    public const int LocateLandingBlocks = 6;

    // --- Who raises them (EntGrove) ---

    /// <summary>Seconds between two looks for a site with somebody near, and how near that is.</summary>
    public const float RaiseCheckSeconds = 0.5f;
    public const float RaiseBlocks = 144f;

    /// <summary>One asleep this far from everybody is set aside, to be raised again.</summary>
    public const float SetAsideBlocks = 176f;

    // --- One grown from a suspicious acorn (ForestEntManager.Plant) ---

    /// <summary>How long the oak takes to shoot up; then it wakes.</summary>
    public const float SproutSeconds = 3.2f;

    /// <summary>None takes root nearer another ent than this.</summary>
    public const float PlantApartBlocks = 6f;

    // --- The body ---

    /// <summary>The body it walks and is struck by: its trunk, low enough to pass under an oak's branches.</summary>
    public const float Height = 4.4f;
    public const float HalfExtent = 0.6f;

    /// <summary>How many of the lowest blocks of the oak it passes for are a bare full log: what gives it away lies on
    /// them (<c>TELL_TOP</c> in <c>tools/generate-forest-ent-model.py</c>).</summary>
    public const int TellBlocks = 3;

    /// <summary>The oak's crown comes off it, block by block from the outside in, between these shares of its waking (the last
    /// of it as its roots tear free), and closes round it again over the same stretch of its settling, played backward.</summary>
    public const float CrownFallFrom = 0.14f;
    public const float CrownFallTo = 0.5f;

    /// <summary>In how many steps the crown goes, and the ages an oak shows on its way up from an acorn: a mesh each.</summary>
    public const int ShedStages = 18;
    public const int SproutStages = 28;
    /// <summary>How its age follows the clock as it sprouts: it has most of its crown halfway through its growth, so at an
    /// even pace (1) it would stand finished half the time.</summary>
    public const float SproutPace = 1.7f;

    /// <summary>How long one slain in its sleep stands awake before it dies: long enough that a client hears of it.</summary>
    public const float SlainAsleepSeconds = 0.4f;

    /// <summary>Half the edge of the trunk nobody walks through while it sleeps.</summary>
    public const float TrunkHalfExtent = 0.5f;

    public const float WalkClipSpeed = 2.4f;
    public static readonly float[] WalkSpeed = [2.8f, 3.7f];
    /// <summary>Radians per second it turns.</summary>
    public static readonly float[] TurnRate = [2.1f, 2.9f];

    /// <summary>The health share it rages under.</summary>
    public const float RageShare = 0.5f;

    /// <summary>How much longer than authored a wind-up plays before it rages.</summary>
    public const float CalmWindupFactor = 1.2f;

    // --- The fight ---

    /// <summary>Whoever is this near its roots' old place is in the fight; a blow from farther off counts for nothing.</summary>
    public const float FightRadius = 30f;

    /// <summary>How far from that place it follows anybody.</summary>
    public const float LeashRadius = 20f;

    /// <summary>Seconds without a fighter before it goes back to its place, and the most it takes to get there.</summary>
    public const float ResetSeconds = 9f;
    public const float ReturnSeconds = 14f;

    public static readonly float[] AttackGapSeconds = [1.2f, 0.7f];
    /// <summary>It walks no nearer to a fighter than this, and strikes with an arm at one no farther than that.</summary>
    public const float StalkBlocks = 2.4f;
    public const float ArmReach = 5f;
    /// <summary>The most seconds it turns toward its aim before it strikes whatever it faces.</summary>
    public const float SquareSeconds = 1.6f;
    /// <summary>The same before the arm that follows a raging slam.</summary>
    public const float FollowUpSquareSeconds = 0.25f;
    /// <summary>A near fighter this far off its heading is stomped at rather than swung at, in degrees.</summary>
    public const float BehindDegrees = 95f;
    /// <summary>Every so many attacks at somebody near is one of its far ones.</summary>
    public const int NearCycle = 5;

    /// <summary>Seconds it goes round what stands in its way, and by how much it turns off for that, in degrees.</summary>
    public const float DetourSeconds = 0.9f;
    public const float DetourDegrees = 70f;

    public const float SlamAhead = 2.7f;
    public const float SlamRadius = 2.6f;

    public const float SweepReach = 5.2f;
    public const float SweepHalfAngleDegrees = 80f;

    public const float StompRadius = 3.2f;
    /// <summary>The root lines a stomp sends out all round, and the stretches of each: no more than the rig has roots.</summary>
    public static readonly int[] StompLines = [4, 5];
    public const int StompSegments = 3;
    public const float StompSegmentLength = 3f;
    public const float StompSegmentHalfWidth = 0.9f;
    /// <summary>Seconds after its feet come down that the first roots break the ground, and from one stretch to the next.</summary>
    public const float StompRootSeconds = 0.3f;
    public const float StompStepSeconds = 0.18f;

    /// <summary>The strip its trunk falls on, from its feet, and how far somebody may stand for it to try.</summary>
    public const float ToppleLength = 8f;
    public const float ToppleHalfWidth = 1.3f;
    public const float ToppleReach = 9f;

    /// <summary>The ground its fists pound, before it, and how far each of the waves they start runs.</summary>
    public const float QuakeAhead = 1.9f;
    public const float QuakeRadius = 2.2f;
    public static readonly float[] QuakeReach = [10f, 14f];

    /// <summary>The waves of roots that come up under everybody while it holds its hands in the ground, the seconds from one
    /// to the next, and the warning of each.</summary>
    public static readonly int[] GraspWaves = [3, 5];
    public static readonly float[] GraspGapSeconds = [0.8f, 0.6f];
    public static readonly float[] GraspAnnounceSeconds = [1.1f, 0.9f];
    public const float GraspRadius = 1.5f;

    /// <summary>The acorns one shake brings down, half of them at the most on fighters and the rest up to
    /// <see cref="AcornSpread"/> round it; from how high, and the seconds from its shake to the first and from each to the
    /// next. The rig has a part for each.</summary>
    public static readonly int[] Acorns = [7, 12];
    public const float AcornSpread = 10f;
    public const float AcornDrop = 12f;
    public const float AcornLeadSeconds = 1f;
    public const float AcornGapSeconds = 0.13f;
}
