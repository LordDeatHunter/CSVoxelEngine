namespace VoxelEngine.Config;

/// <summary>
/// Tuning for the ring traits <c>pull</c>, <c>lift</c>, <c>bounce</c>, <c>repeat</c>, <c>devour</c>, <c>phase</c>,
/// <c>seek</c>, <c>glow</c> and <c>blind</c> (<c>Magic/Arcana/Casting/Traits</c>), which work on every form. A trait's
/// shares of the numbers are data (<c>assets/data/arcana/traits.json</c>); these are the constants of what it does.
/// First guesses.
/// </summary>
public static class FieldTraitsConfig
{
    // --- Pull ---

    /// <summary>The pull a hit mob gets toward where the spell came from, blocks a second, and what each point adds.</summary>
    public const float PullHitSpeed = 5f;
    public const float PullHitPerStrength = 2f;

    /// <summary>The swirl a landing leaves: its radius per block of the landing's size, how long it draws per point,
    /// and the speed it draws at, blocks a second.</summary>
    public const float PullSwirlRadiusPerSize = 1.6f;
    public const float PullSwirlMinRadius = 2.5f;
    public const float PullSwirlSeconds = 0.8f;
    public const float PullSwirlSpeed = 5f;

    // --- Lift ---

    /// <summary>The upward speed a lifted mob gets, blocks a second, and what each point adds.</summary>
    public const float LiftSpeed = 7f;
    public const float LiftPerStrength = 2f;

    /// <summary>The extra upward speed a falling form leaves the staff with, per point, blocks a second.</summary>
    public const float LiftFlipSpeed = 5f;

    // --- Bounce ---

    /// <summary>What a bouncing body keeps of its speed after a bounce.</summary>
    public const float BounceKeep = 0.7f;

    /// <summary>The radius around the staff's tip within which a held form returns arrows and enemy spells, and what
    /// each point adds, in blocks.</summary>
    public const float BounceShieldRadius = 1.6f;
    public const float BounceShieldPerStrength = 0.6f;

    // --- Repeat ---

    /// <summary>Seconds between a delivery and each of its echoes.</summary>
    public const float RepeatDelaySeconds = 0.6f;

    /// <summary>How often a held form echoes while it is held, in seconds: each echo stands for that much holding.</summary>
    public const float RepeatHeldGapSeconds = 0.5f;

    // --- Devour ---

    /// <summary>What each meal adds to a devouring spell's damage, per point.</summary>
    public const float DevourPerMeal = 0.2f;

    /// <summary>The most meals that count.</summary>
    public const int DevourMaxMeals = 8;

    /// <summary>The share of the spell's damage it bites its caster for when it ate nothing, and how fast the hungry
    /// remnant flies back, blocks a second.</summary>
    public const float DevourStarvedShare = 0.35f;
    public const float DevourReturnSpeed = 12f;

    // --- Phase ---

    /// <summary>How many cells around a phasing spell's landing it shatters, per point (a cube's half side).</summary>
    public const int PhaseShatterReach = 1;

    /// <summary>How thick a wall a phasing ground run (spikes, vines) burrows through to come out on its far side, in
    /// blocks, per point.</summary>
    public const int PhaseRunWallBlocks = 3;

    // --- Seek ---

    /// <summary>How far a seeking form looks for a mob, in blocks, per point.</summary>
    public const float SeekReach = 8f;

    /// <summary>How sharply a seeking bolt turns, radians a second per point.</summary>
    public const float SeekTurnRate = 3f;

    /// <summary>The cosine of the widest angle off its way a seeking form still turns toward a mob.</summary>
    public const float SeekConeCos = 0.5f;

    /// <summary>How fast a seeking boulder rolls after a mob once it landed, blocks a second, and for how long.</summary>
    public const float SeekRollSpeed = 6f;
    public const float SeekRollSeconds = 2.5f;

    /// <summary>How often a seeking ground run (spikes, vines) looks for a mob to turn toward, in blocks run, and how
    /// far it turns each time, radians per point.</summary>
    public const float SeekRunLookBlocks = 1f;
    public const float SeekRunTurn = 0.35f;

    /// <summary>How far past the edge of its cone a seeking gust turns its aim toward a mob, radians per point.</summary>
    public const float SeekAimTurn = 0.3f;

    // --- Glow ---

    /// <summary>What a glowing hit deals an undead mob, as a factor.</summary>
    public const float GlowUndeadFactor = 2f;

    /// <summary>Seconds a glowing hit blinds a mob.</summary>
    public const float GlowBlindSeconds = 1.2f;

    /// <summary>Seconds a glow mote stays lit at strength 1, and what each further point adds.</summary>
    public const float GlowMoteSeconds = 5f;
    public const float GlowMotePerStrength = 2.5f;

    /// <summary>The least distance between two motes of one caster, in blocks: a held form lights its path, not one cell
    /// a hundred times.</summary>
    public const float GlowMoteSpacing = 2.5f;

    /// <summary>A mote's drawn radius and how bright its point light is.</summary>
    public const float GlowMoteRadius = 0.22f;
    public const float GlowMoteLight = 1.6f;

    // --- Blind ---

    /// <summary>Seconds a blinded mob forgets its target, per point.</summary>
    public const float BlindSeconds = 2.5f;
}
