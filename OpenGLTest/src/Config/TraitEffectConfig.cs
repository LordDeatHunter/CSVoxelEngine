namespace VoxelEngine.Config;

/// <summary>
/// What the traits of the first set do (<c>Magic/Arcana/Casting/Traits</c>): root, chain, leech, stick, linger, cloud,
/// split, wither, encase and skyfall. A trait's shares of cost, power, reach and size are data
/// (<c>assets/data/arcana/traits.json</c>); these are the constants its class works with. First guesses.
/// </summary>
public static class TraitEffectConfig
{
    /// <summary>What a spell cast once counts as dealing a second, as a share of its power: the measure a patch, a
    /// cloud and a bolt from the sky take their damage from (a held form's is its own damage a second).</summary>
    public const float CastOncePowerPerSecond = 0.5f;

    // --- Root and encase (holds) ---

    /// <summary>The share of the rooted effect's own duration a root of strength 0 would give, and what each point adds.</summary>
    public const float RootDurationBase = 0.5f;
    public const float RootDurationPerStrength = 0.5f;

    /// <summary>The same for the encased effect.</summary>
    public const float EncaseDurationBase = 0.6f;
    public const float EncaseDurationPerStrength = 0.4f;

    /// <summary>Seconds a mob that was just held cannot be held again by the same kind of hold, so a held spell
    /// never pins it for good.</summary>
    public const float HoldRestSeconds = 3f;

    /// <summary>Seconds between two growths a root asks of the cells it touches.</summary>
    public const float RootGrowGapSeconds = 0.6f;

    // --- Chain ---

    /// <summary>How far a chained hit jumps, blocks, and the share of the hit's damage the jump deals.</summary>
    public const float ChainTraitReachBlocks = 5f;
    public const float ChainTraitShare = 0.6f;

    /// <summary>Seconds between two shocks a caster standing in water takes from its own held chain.</summary>
    public const float ChainSelfShockGapSeconds = 0.6f;

    // --- Leech ---

    /// <summary>The share of the damage dealt that heals the caster, per point of strength.</summary>
    public const float LeechShare = 0.2f;

    /// <summary>How fast the thread of life flies back to the caster, blocks a second, and the least time between two.</summary>
    public const float ThreadSpeed = 16f;
    public const float ThreadGapSeconds = 0.18f;

    // --- Stick ---

    /// <summary>Seconds shards stay in a mob at strength 0 and what each point adds.</summary>
    public const float StickSecondsBase = 3f;
    public const float StickSecondsPerStrength = 2f;

    /// <summary>Seconds between two points of bleeding.</summary>
    public const float StickBleedSeconds = 1.25f;

    // --- Linger and cloud (zones) ---

    /// <summary>A patch's radius and life at strength 1, and what each further point adds.</summary>
    public const float PatchRadius = 1.3f;
    public const float PatchRadiusPerStrength = 0.3f;
    public const float PatchSeconds = 3.5f;
    public const float PatchSecondsPerStrength = 1.5f;

    /// <summary>The same for a cloud, and how high over its landing it hangs.</summary>
    public const float CloudRadius = 1.7f;
    public const float CloudRadiusPerStrength = 0.35f;
    public const float CloudSeconds = 4f;
    public const float CloudSecondsPerStrength = 1.5f;
    public const float CloudHoverBlocks = 0.9f;

    /// <summary>Seconds between two ticks of a zone, the share of the spell's damage a second it deals, and the
    /// least time between two zones of one caster.</summary>
    public const float ZoneTickSeconds = 0.5f;
    public const float ZoneDamageShare = 0.5f;
    public const float ZoneGapSeconds = 0.7f;

    /// <summary>How far under a landing the ground a patch lies on may be, in blocks.</summary>
    public const int PatchGroundSearchBlocks = 4;

    // --- Split ---

    /// <summary>The share of the spell's damage a splinter deals, how far it flies and how wide the fan is, radians
    /// between two neighbors.</summary>
    public const float SplitShare = 0.4f;
    public const float SplitRangeBlocks = 6f;
    public const float SplitFanStep = 0.7f;
    public const float SplitLift = 0.2f;
    public const float SplitGapSeconds = 0.5f;

    // --- Wither ---

    /// <summary>The share of the withering effect's own duration a wither of strength 0 would give, and what each
    /// point adds.</summary>
    public const float WitherDurationBase = 0.5f;
    public const float WitherDurationPerStrength = 0.35f;
    public const float WitherWiltGapSeconds = 0.3f;

    // --- Skyfall ---

    /// <summary>Seconds from the landing to the strike, the strike's radius, the share of a second of the spell's
    /// damage it deals, and the least time between two.</summary>
    public const float SkyfallDelaySeconds = 0.3f;
    public const float SkyfallRadius = 2.2f;
    public const float SkyfallDamageSeconds = 1.6f;
    public const float SkyfallGapSeconds = 1.2f;

    /// <summary>How far up the sky must be open over the landing, and how tall the drawn bolt is.</summary>
    public const int SkyfallOpenBlocks = 40;
    public const float SkyfallBoltBlocks = 26f;
}
