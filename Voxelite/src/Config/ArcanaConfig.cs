namespace VoxelEngine.Config;

/// <summary>
/// Tuning for the arcana rules (<c>Magic/Arcana</c>): how much of a crafted thing's inputs its aspects keep, what an
/// orb holds, how a greater heart and a health-paid spell scale, and the limits of a player's spell names. The
/// aspects, traits and forms themselves are data under <c>assets/data/arcana</c>. The values are first guesses.
/// </summary>
public static class ArcanaConfig
{
    /// <summary>
    /// The share of its inputs' aspects a crafted, cooked, smelted or cast thing keeps (the rest is lost in the
    /// making), so no chain of recipes ever ends with more than it started from. Below 1 by rule.
    /// </summary>
    public const double RecipeKeep = 0.8;

    /// <summary>The most aspects a thing's derived list keeps, strongest first (a long recipe chain stays readable).</summary>
    public const int MaxAspectsPerThing = 5;

    /// <summary>How many gas units fill one normal orb.</summary>
    public const int OrbCapacity = 100;

    /// <summary>How many gas units of a greater aspect fill one greater orb: less, since greater gas is rare (bosses,
    /// rare things) and comes in small amounts.</summary>
    public const int GreaterOrbCapacity = 25;

    /// <summary>What kills a player who pays a blood spell with health they did not have to spare (never through a
    /// cast, which is refused first; only a hit landing in the same moment).</summary>
    public const string BloodDeathMessage = "bled out over their own spell";

    /// <summary>The most ring places a circle has (positions 0..3 in order round the heart).</summary>
    public const int RingPlaces = 4;

    /// <summary>What a greater (tier 2) heart multiplies its form's mana cost by.</summary>
    public const float GreaterHeartCostFactor = 1.75f;

    /// <summary>What a greater heart multiplies its form's power by.</summary>
    public const float GreaterHeartPowerFactor = 1.5f;

    /// <summary>What a staff multiplies the cost and the power of a spell of its favorite aspect by.</summary>
    public const float FavoriteCostFactor = 0.8f;
    public const float FavoritePowerFactor = 1.2f;

    /// <summary>Health paid per point of mana cost when the spell is paid in blood.</summary>
    public const float HealthPerMana = 0.25f;

    /// <summary>The lowest a trait sum may scale a form's power, reach, size or duration to.</summary>
    public const float MinStatScale = 0.25f;

    /// <summary>The longest name a player may give a discovered spell, in characters.</summary>
    public const int MaxSpellNameLength = 32;
}
