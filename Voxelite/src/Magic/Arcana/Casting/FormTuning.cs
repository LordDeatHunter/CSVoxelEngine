namespace VoxelEngine.Magic.Arcana.Casting;

/// <summary>
/// The knobs a trait may turn on any form (<see cref="ISpellTrait.Tune"/>), all neutral by default: a form reads the
/// ones that mean something to it and ignores the rest.
/// </summary>
internal struct FormTuning()
{
    /// <summary>What a falling form's gravity is multiplied by (heavy drops harder).</summary>
    public float Gravity = 1f;

    /// <summary>What a hit's knockback is multiplied by.</summary>
    public float Knockback = 1f;

    /// <summary>How many times a traveling form bounces off a block instead of stopping; a form that does not travel
    /// returns the arrows and enemy spells that reach it while this is above 0.</summary>
    public int Bounces;

    /// <summary>How strongly a form steers itself at mobs (0: it goes where it was sent).</summary>
    public int Seek;

    /// <summary>How strongly a form passes through blocks (0: blocks stop it).</summary>
    public int Phase;

    /// <summary>How strongly a form lifts what it hits, and a falling form flips upward before it falls.</summary>
    public int Lift;

    /// <summary>How strongly a form draws things in on top of what it does.</summary>
    public int Pull;

    /// <summary>How strongly a form grows with what it eats (<see cref="FormCast.Meals"/>).</summary>
    public int Hunger;

    /// <summary>What a hit on an undead mob is multiplied by.</summary>
    public float UndeadDamage = 1f;
}
