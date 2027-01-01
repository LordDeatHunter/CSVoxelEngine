namespace VoxelEngine.Config;

/// <summary>
/// How the spell forms of the first set move and hit (<c>Magic/Arcana/Casting/Forms</c>): the ground runs (frost's
/// spikes, growth's vines), water's jet, air's gust, storm's chain bolt, blood's lance and metal's volley, plus the
/// limits every caster's bodies keep. A form's reach, size and power are data (<c>assets/data/arcana/aspects</c>);
/// these are the constants the code multiplies them with. First guesses.
/// </summary>
public static class FormFlightConfig
{
    /// <summary>The most spell bodies one caster may have alive; past it that caster's oldest ends.</summary>
    public const int MaxBodiesPerCaster = 40;

    /// <summary>The heading a standing shape's view carries in its velocity is scaled by this, far below any speed,
    /// so a mirror that moves bodies along their velocity leaves it where it is.</summary>
    public const float HeadingScale = 0.001f;

    // --- Who resists being held or thrown ---

    /// <summary>The body half extent from which a mob is big, in blocks.</summary>
    public const float BigMobHalfExtent = 0.95f;

    /// <summary>The share of a hold's time and a shove's speed a big mob takes; a boss takes none.</summary>
    public const float BigMobHoldShare = 0.35f;

    // --- Ground runs (spikes, vines) ---

    /// <summary>How high a run climbs in one step and how far it drops, in blocks.</summary>
    public const int RunStepUpBlocks = 1;
    public const int RunDropBlocks = 3;

    /// <summary>The widest gap a run crosses, in blocks; a wider one ends it.</summary>
    public const float RunMaxGapBlocks = 1.6f;

    /// <summary>How far ahead of the caster's feet a run starts.</summary>
    public const float RunStartBlocks = 0.9f;

    // --- Spikes ---

    /// <summary>How fast the run of spikes travels, blocks a second, and how far apart the spikes stand.</summary>
    public const float SpikeRunSpeed = 16f;
    public const float SpikeSpacingBlocks = 0.85f;

    /// <summary>A spike's height per block of the reading's size, and how far it leans off the run's line.</summary>
    public const float SpikeHeightPerSize = 1.5f;
    public const float SpikeStaggerBlocks = 0.16f;

    /// <summary>Seconds a spike stands before it shatters, and how much each one further along the run adds.</summary>
    public const float SpikeStandSeconds = 0.85f;
    public const float SpikeStandPerSpike = 0.03f;

    /// <summary>The half extent of the box a spike pierces, as a share of its height, and its least.</summary>
    public const float SpikeHitShare = 0.4f;
    public const float SpikeMinHitHalf = 0.4f;

    // --- Vines ---

    /// <summary>How fast vines creep, blocks a second, and the length of one stretch.</summary>
    public const float VineRunSpeed = 7.5f;
    public const float VineSegmentBlocks = 1f;

    /// <summary>Seconds a stretch of vine lies before it withers, and how long the withering takes.</summary>
    public const float VineSeconds = 2.6f;
    public const float VineWitherSeconds = 0.5f;

    /// <summary>A branch leaves every this many stretches, turned by this angle (radians) to alternating sides, and
    /// creeps this share of what is left of the reach.</summary>
    public const int VineBranchEvery = 3;
    public const float VineBranchAngle = 0.7f;
    public const float VineBranchReachShare = 0.5f;

    /// <summary>How close to the creeping front a mob is grabbed, sideways and in height.</summary>
    public const float VineGrabBlocks = 0.75f;
    public const float VineGrabHeightBlocks = 1.4f;

    // --- Jet (held) ---

    /// <summary>The jet's speed, blocks a second, and the gravity that bends it, blocks a second squared.</summary>
    public const float JetSpeed = 26f;
    public const float JetGravity = 9f;

    /// <summary>The length of one traced stretch of the jet and its half width per block of the reading's size.</summary>
    public const float JetStepBlocks = 0.6f;
    public const float JetHalfWidthPerSize = 0.45f;

    /// <summary>The shove the jet gives the mob it lands on, blocks a second.</summary>
    public const float JetShoveSpeed = 7f;

    /// <summary>How near the stream a drop is washed along, and the push a second it gets.</summary>
    public const float JetWashBlocks = 0.7f;
    public const float JetWashPush = 28f;

    // --- Gust ---

    /// <summary>The gust cone's half angle in radians at no size, what each block of size adds, and its widest.</summary>
    public const float GustHalfAngle = 0.26f;
    public const float GustHalfAnglePerSize = 0.12f;
    public const float GustMaxHalfAngle = 0.9f;

    /// <summary>The shove at the staff, blocks a second, the share left at the end of the reach, and its lift.</summary>
    public const float GustShoveSpeed = 12f;
    public const float GustFarShare = 0.4f;
    public const float GustLift = 0.3f;

    /// <summary>The push a drop and an arrow in the gust get, blocks a second.</summary>
    public const float GustDropPush = 9f;
    public const float GustArrowPush = 14f;

    /// <summary>How fast the drawn crescents fly and how many there are.</summary>
    public const float GustFlySpeed = 18f;
    public const int GustCrescents = 3;

    /// <summary>The widest a gust's landing at the end of its middle reaches, in blocks (what a pull or a blind
    /// there spreads over).</summary>
    public const float GustLandSize = 3f;

    /// <summary>The torn grass and dust a gust sweeps off the ground where it is drawn (<c>GustSweep</c>): how often
    /// each crescent throws, at how many spots across its front, how many chips a plant and the bare ground give, how
    /// deep under the crescent the ground is looked for, and how the chips fly (along the gust, with a little
    /// lift).</summary>
    public const float GustSweepSeconds = 0.05f;
    public const int GustSweepSpots = 5;
    public const int GustSweepPlantChips = 3;
    public const int GustSweepGroundChips = 2;
    public const int GustSweepDepth = 3;
    public const float GustSweepDrift = 7f;
    public const float GustSweepLift = 4f;
    public const float GustSweepSpeed = 1.4f;
    public const float GustSweepSize = 0.2f;

    // --- Chain bolt ---

    /// <summary>How many times the bolt jumps on by itself, and what each point of the chain trait adds.</summary>
    public const int ChainBaseJumps = 2;
    public const int ChainJumpsPerStrength = 1;

    /// <summary>How far a jump reaches, in blocks per block of the reading's reach, and its least.</summary>
    public const float ChainJumpReachShare = 0.3f;
    public const float ChainMinJumpBlocks = 4f;

    /// <summary>What a jump's reach is multiplied by through water, a wet mob or one with metal stuck in it.</summary>
    public const float ChainConductFactor = 1.8f;

    /// <summary>The share of the damage each further jump keeps.</summary>
    public const float ChainFalloff = 0.75f;

    /// <summary>Seconds an arc stays drawn.</summary>
    public const float ArcSeconds = 0.24f;

    /// <summary>The share of the cast's damage the caster takes when it casts a chain standing in water.</summary>
    public const float ChainSelfShockShare = 0.25f;
    public const string ChainSelfDeathMessage = "was shocked by their own storm";

    // --- Lance ---

    /// <summary>The lance's speed, blocks a second, and the half extent of what it pierces.</summary>
    public const float LanceSpeed = 60f;
    public const float LanceHalfExtent = 0.22f;

    // --- Volley ---

    /// <summary>How many shards a volley throws at <see cref="VolleyPlainSize"/>, how many more per block of size
    /// above it, and the most.</summary>
    public const int VolleyShards = 5;
    public const float VolleyPlainSize = 0.3f;
    public const float VolleyShardsPerSize = 14f;
    public const int VolleyMaxShards = 9;

    /// <summary>The angle between two neighbors of the fan, radians, and how much every other one is lifted.</summary>
    public const float VolleyFanStep = 0.055f;
    public const float VolleyLift = 0.02f;

    /// <summary>A shard's speed, the gravity on it, its half extent and the share of the cast's damage it deals.</summary>
    public const float ShardSpeed = 40f;
    public const float ShardGravity = 5f;
    public const float ShardHalfExtent = 0.12f;
    public const float ShardDamageShare = 0.4f;

    /// <summary>Seconds a shard stays stuck in a wall.</summary>
    public const float ShardStickSeconds = 1.4f;
}
