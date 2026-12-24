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
}
