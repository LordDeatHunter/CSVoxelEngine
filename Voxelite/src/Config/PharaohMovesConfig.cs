namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the pharaoh's moves (<c>Entities/PyramidMobs/PharaohCombat</c>), apart from its body's, in
/// <see cref="PyramidMobConfig"/>. Sizes are in blocks, times in seconds, damage raw: a full bronze kit's armor takes 22
/// off each blow, so its wearer, with 130 health, loses about an eighth to a fifth of it to a plain blow and up to two fifths
/// to a great announced one struck in his rage. A lead is the time from a mark's first sight to its blow and
/// is never shorter than <see cref="LeastLead"/>.
/// </summary>
public static class PharaohMovesConfig
{
    /// <summary>The shortest warning any mark gives: a walking player gets about three and a half blocks in it.</summary>
    public const float LeastLead = 0.45f;

    /// <summary>How far under and over a mark's ground a fighter's feet may be for a blow out of the floor to reach them.</summary>
    public const float BandBelow = 1.6f;
    public const float BandAbove = 2.4f;
    /// <summary>What runs along the floor (a beam, the scarabs) misses feet higher than this over it, standing and in a
    /// jump.</summary>
    public const float LowGroundedHeight = 0.9f;
    public const float LowAirborneHeight = 0.55f;
    /// <summary>A fighter's own half width, added to what sweeps over them.</summary>
    public const float BodySlack = 0.3f;

    // --- The blows (raw) ---
    public const int CutDamage = 40;
    public const int CleaveDamage = 58;
    public const int SpinDamage = 54;
    public const int LandingDamage = 52;
    public const int CrookDamage = 38;
    public const int BladeDamage = 48;
    public const int ObeliskDamage = 50;
    public const int BeamDamage = 42;
    public const int SwarmDamage = 38;
    public const int StormDamage = 36;
    public const int JudgmentDamage = 64;

    // --- The khopesh ---
    /// <summary>A cut covers a wide fan before him; each carries him a step forward.</summary>
    public const float CutReach = 3.3f;
    public const float CutHalfAngle = 1.1f;
    public const float CutStepSpeed = 3.4f;
    /// <summary>The first ending: straight down before him, long and narrow. The second: all round him.</summary>
    public const float CleaveLength = 5.6f;
    public const float CleaveHalfWidth = 0.95f;
    public const float SpinRadius = 3.7f;
    /// <summary>Thrown, it flies this far at most and comes back round a bow this wide.</summary>
    public const float BladeReach = 18f;
    public const float BladeHalfWidth = 0.75f;
    public const float BladeFlightSeconds = 1.7f;
    public const float BladeBow = 5.5f;
    /// <summary>How high over its mark the blade flies, and the feet it passes under.</summary>
    public const float BladeHeight = 1.05f;
    public const float BladeClears = 1.35f;
    public const float BladeSpareSeconds = 0.5f;

    // --- The sand step ---
    /// <summary>He forms this far from where he takes the fighter to be, and his cut there reaches this far.</summary>
    public const float LandingBeside = 1.3f;
    public const float LandingRadius = 2.7f;

    // --- The crook ---
    public const float CrookHalfWidth = 0.95f;
    /// <summary>A caught fighter is dragged to this far from him, over at most this many blocks.</summary>
    public const float PullStopBlocks = 2.2f;
    public const float PullMaxBlocks = 13f;
    public const float PullLift = 4.5f;
    /// <summary>How long nothing else of his can strike somebody he dragged in: time to stand up and get clear.</summary>
    public const float PullMercySeconds = 1.3f;

    // --- The obelisks ---
    public const int Obelisks = 3;
    public const int RageObelisks = 4;
    public const float ObeliskRadius = 1.15f;
    /// <summary>Half the width of one's shaft, which stops a curse, a beam and the sun.</summary>
    public const float ObeliskHalfWidth = 0.55f;
    public const float ObeliskHeight = 3.9f;
    public const float ObeliskSinkSeconds = 0.6f;
    public const float ObeliskSpacing = 4.4f;
    public const float BeamHalfWidth = 0.45f;
    public const float BeamLead = 1.3f;
    public const float BeamSeconds = 5f;
    public const float BeamSpareSeconds = 1f;
    /// <summary>In his rage each obelisk fires one ray this long that turns by this much (radians) instead.</summary>
    public const float RayLength = 7f;
    public const float RayTurn = 2.9f;

    // --- The scarabs ---
    public const float SwarmRadius = 1.25f;
    public const float SwarmLead = 1.1f;
    public const float SwarmSeconds = 7f;
    /// <summary>Slower than a walking player, and slow to turn; it climbs after one who stands higher.</summary>
    public const float SwarmSpeed = 6.1f;
    public const float SwarmTurnRate = 1.5f;
    public const float SwarmClimbSpeed = 2.6f;
    public const float SwarmSpareSeconds = 1.1f;
    /// <summary>How near a burning block (one that warms) sets them alight.</summary>
    public const float SwarmBurnBlocks = 1.6f;

    // --- The sandstorm ---
    public const float StormEyeRadius = 3.5f;
    public const float StormReach = 18f;
    public const float StormLead = 2.7f;
    public const float StormSeconds = 7f;
    public const float StormEyeSpeed = 1.5f;
    public const float StormSpareSeconds = 1.1f;
    public const float StormSlowness = 1f;

    // --- The judgment of the sun ---
    public const int JudgmentFlares = 3;
    public const float JudgmentFirstLead = 3.3f;
    public const float JudgmentNextLead = 2.6f;
    /// <summary>How long a shadow an obelisk throws, and how far from one the sun stands at least.</summary>
    public const float ShadeLength = 4.5f;
    public const float JudgmentSunClear = 3f;
    /// <summary>What the edge of a shadow forgives.</summary>
    public const float ShadeSlack = 0.25f;

    // --- The curse ---
    public const int CurseFan = 3;
    public const int RageCurseFan = 5;
    public const float CurseFanStep = 0.24f;
    public const float CurseSpeed = 13f;
    /// <summary>The homing orb: slow, and slow to turn.</summary>
    public const float OrbSpeed = 6.4f;
    public const float OrbTurnRate = 1.5f;
    public const float OrbSeconds = 6.5f;

    // --- The sand ward ---
    /// <summary>Shots struck from farther off than this are far shots; so much damage of them within a few seconds raises the
    /// ward, which then swallows them until somebody comes this near or its time is up.</summary>
    public const float WardFarBlocks = 7f;
    public const float WardDropBlocks = 4.5f;
    public const float WardDamage = 70f;
    public const float WardForgetPerSecond = 7f;
    public const float WardSeconds = 6f;
    public const float WardCooldownSeconds = 17f;
    /// <summary>The most swallowed shots it owes back at a time, and how long after swallowing one it returns it.</summary>
    public const int WardMostReturns = 3;
    public const float WardReturnSeconds = 0.6f;

    // --- Whom he goes for ---
    /// <summary>Within this of him, at about his height, a fighter is in reach.</summary>
    public const float ReachBlocks = 4.4f;
    public const float ReachHeight = 1.9f;
    /// <summary>How long a fighter may stay out of reach, not aimed at, before a move meant for them; each such move
    /// shortens the wait, down to the least, until they have fought within reach for a while.</summary>
    public const float PatienceSeconds = 3f;
    public const float PatienceStep = 0.45f;
    public const float LeastPatienceSeconds = 1f;
    public const float ForgiveSeconds = 2.5f;
    /// <summary>The time between two of his great works (obelisks, scarabs, sandstorm, judgment), calm and in his rage.</summary>
    public const float FirstWorkSeconds = 7f;
    public const float WorkSeconds = 14f;
    public const float RageWorkSeconds = 10f;
    /// <summary>The chance a combo of his rage goes straight on into a sand step.</summary>
    public const float RageFollowChance = 0.4f;
    /// <summary>How long after any landed blow the same fighter is spared another of the same kind.</summary>
    public const float SpareSeconds = 0.35f;
}
