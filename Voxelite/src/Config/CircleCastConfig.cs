namespace VoxelEngine.Config;

/// <summary>
/// Tuning for casting a spell circle (<c>Magic/Arcana/Casting</c>): how a reading's numbers become damage, how the
/// three first forms fly, and what the five first traits do. A form's base numbers and a trait's shares are data
/// (<c>assets/data/arcana</c>); these are the constants the code multiplies them with. First guesses.
/// </summary>
public static class CircleCastConfig
{
    /// <summary>Damage a second a held form deals per point of its reading's power.</summary>
    public const float HeldDamagePerPower = 2.5f;

    /// <summary>The shortest aim a cast is resolved over, in blocks: a form with a tiny reach still aims past its nose.</summary>
    public const float MinAimBlocks = 4f;

    /// <summary>The most spell bodies alive at once; past it the oldest ends. Room for a handful of casters at
    /// <see cref="FormFlightConfig.MaxBodiesPerCaster"/> each, and under the 255 one viewer is sent.</summary>
    public const int MaxBodies = 200;

    /// <summary>The longest any spell body lives, in seconds.</summary>
    public const float BodyLifeSeconds = 8f;

    /// <summary>How far from a player a spell body is still sent to it, in blocks.</summary>
    public const float BodyNetRangeBlocks = 96f;

    // --- The plain bolt every form without its own class casts ---

    /// <summary>The least distance a plain bolt flies, in blocks, whatever its form's reach.</summary>
    public const float PlainBoltMinRange = 12f;

    /// <summary>A plain bolt's drawn radius in blocks.</summary>
    public const float PlainBoltRadius = 0.3f;

    // --- Spray (held) ---

    /// <summary>The spray cone's half angle per block of the reading's size at one block of reach, as a tangent.</summary>
    public const float SprayWidthPerSize = 1.6f;

    /// <summary>The narrowest and the widest a spray's cone may be, half angle in radians.</summary>
    public const float SprayMinHalfAngle = 0.14f;
    public const float SprayMaxHalfAngle = 0.6f;

    // --- Boulder (thrown) ---

    /// <summary>A boulder's launch speed in blocks a second.</summary>
    public const float BoulderSpeed = 17f;

    /// <summary>Gravity on a boulder, blocks a second squared, before <c>heavy</c> scales it.</summary>
    public const float BoulderGravity = 22f;

    /// <summary>A boulder's radius per block of the reading's size.</summary>
    public const float BoulderRadiusPerSize = 0.5f;

    /// <summary>How far around its landing a boulder still hurts, per block of its radius.</summary>
    public const float BoulderSplashPerRadius = 3f;

    /// <summary>The share of its damage a boulder deals the mobs around its landing.</summary>
    public const float BoulderSplashShare = 0.5f;

    // --- Traits ---

    /// <summary>The share of the burning effect's own duration a burn of strength 0 would give, and what each point adds.</summary>
    public const float BurnDurationBase = 0.4f;
    public const float BurnDurationPerStrength = 0.3f;

    /// <summary>The same for chill's frostburn.</summary>
    public const float ChillDurationBase = 0.3f;
    public const float ChillDurationPerStrength = 0.3f;

    /// <summary>The chill strength from which still water it touches freezes.</summary>
    public const int ChillFreezeStrength = 2;

    /// <summary>Seconds a soaked mob stays wet.</summary>
    public const float WetSeconds = 12f;

    /// <summary>The shove a soak gives, blocks a second.</summary>
    public const float SoakShoveSpeed = 2.5f;

    /// <summary>A push's shove at strength 1 and what each further point adds, blocks a second.</summary>
    public const float PushShoveSpeed = 9f;
    public const float PushShovePerStrength = 3f;

    /// <summary>How much of a push's shove points upward.</summary>
    public const float PushLift = 0.35f;

    /// <summary>What each point of heavy adds to a falling form's gravity and to its hit's knockback, as shares.</summary>
    public const float HeavyGravityPerStrength = 0.4f;
    public const float HeavyKnockbackPerStrength = 0.5f;

    // --- How it is drawn ---

    /// <summary>Puffs a second a held stream sheds, how long one lives and how big it starts, in blocks.</summary>
    public const float StreamPuffsPerSecond = 34f;
    public const float StreamPuffSeconds = 0.42f;
    public const float StreamPuffStartBlocks = 0.3f;

    /// <summary>The most stream puffs on screen.</summary>
    public const int MaxStreamPuffs = 384;

    /// <summary>The most impact sprites playing at once.</summary>
    public const int MaxImpactSprites = 32;

    /// <summary>Seconds between the sparks a flying spell body trails.</summary>
    public const float BodyTrailSeconds = 0.05f;

    // --- Discovery flourish ---

    /// <summary>Seconds the "spell discovered" card stays, and how long it takes to come and go.</summary>
    /// <summary>The circle screen's hint names a spell's cost by its share of a starting mana pool (per cast, or per
    /// second for a held form): below the first it is a trickle, below the second a small draw, below the third a
    /// fair one, above it a heavy one.</summary>
    public const float HintTrickleShare = 0.04f;
    public const float HintSmallShare = 0.1f;
    public const float HintFairShare = 0.22f;

    public const float DiscoverySeconds = 4.5f;
    public const float DiscoveryFadeSeconds = 0.35f;
}
