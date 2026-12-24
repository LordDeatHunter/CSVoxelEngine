namespace VoxelEngine.Magic.Arcana.Casting;

/// <summary>
/// What one trait of <c>arcana/traits.json</c> does when a form applies it: a class with a parameterless constructor
/// anywhere in the game assembly, found by <see cref="SpellTraits"/> through its <see cref="Id"/>. A form never names a
/// trait: it tells the cast's <see cref="SpellTraits"/> that it hit a mob or touched a cell and reads the
/// <see cref="FormTuning"/> they shaped, so every trait works on every form. A trait with no class yet still counts in
/// the reading's numbers and simply does nothing more. See "How to add a trait" in <c>docs/agents/arcana.md</c>.
/// </summary>
internal interface ISpellTrait
{
    /// <summary>The trait id in <c>traits.json</c>.</summary>
    string Id { get; }

    /// <summary>Shapes how the cast's form flies and hits, once per cast, at <paramref name="strength"/>.</summary>
    void Tune(ref FormTuning tuning, int strength) { }

    /// <summary>The cast is about to be delivered by its form (every tick of a held one): what the trait does
    /// whatever the spell then hits.</summary>
    void OnCast(FormCast cast, int strength) { }

    /// <summary>The form hit a mob (the damage is already dealt).</summary>
    void OnMob(in TraitHit hit) { }

    /// <summary>The form touched a cell.</summary>
    void OnCell(in TraitTouch touch) { }
}
