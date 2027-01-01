namespace VoxelEngine.Config;

/// <summary>
/// Charging a spell that is not held (<c>Magic/Arcana/Casting/Charging</c>): how long the button is held for a tap and
/// for a full charge, what a full charge adds to the cast and to its price, what breaks it, and how its orbs circle the
/// staff's tip. First guesses.
/// </summary>
public static class SpellChargeConfig
{
    /// <summary>A hold up to this long is a tap: the plain cast at its plain price.</summary>
    public const float TapSeconds = 0.25f;

    /// <summary>The hold a full charge takes.</summary>
    public const float FullSeconds = 1.5f;

    /// <summary>The longest a charge is kept; held longer it is dropped without a cast.</summary>
    public const float MaxHoldSeconds = 15f;

    /// <summary>What a full charge adds to the cast's power, size and reach, as shares.</summary>
    public const float PowerAtFull = 0.8f;
    public const float SizeAtFull = 0.5f;
    public const float ReachAtFull = 0.25f;

    /// <summary>What a full charge adds to the price, as a share: never less than what it adds to the power.</summary>
    public const float CostAtFull = 1f;

    /// <summary>A loss of this much health between two ticks breaks a charge.</summary>
    public const int InterruptDamage = 6;

    /// <summary>The most orbs that circle a charging staff.</summary>
    public const int MaxOrbs = 6;

    /// <summary>The orbs' circle around the tip and an orb's size, blocks, at no charge and at a full one.</summary>
    public const float OrbCircleStart = 0.5f;
    public const float OrbCircleFull = 0.3f;
    public const float OrbSizeStart = 0.13f;
    public const float OrbSizeFull = 0.2f;

    /// <summary>Turns a second the orbs make at no charge and at a full one.</summary>
    public const float OrbTurnsStart = 0.7f;
    public const float OrbTurnsFull = 3.6f;
}
