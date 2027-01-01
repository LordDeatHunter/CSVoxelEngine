using VoxelEngine.Entities;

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

    /// <summary>The status effect the trait leaves on a mob it hits, or null for a trait that leaves none: a body proof
    /// against it (<see cref="Mob.ShrugsOff"/>) takes no damage from the spell it leads.</summary>
    string? MobEffect => null;

    /// <summary>Whether the trait drenches what it hits: a spell with one hits a mob water hurts
    /// (<see cref="Entities.Hazards.MobHarm.Water"/>) harder.</summary>
    bool Wets => false;

    /// <summary>Shapes how the cast's form flies and hits, once per cast, at <paramref name="strength"/>.</summary>
    void Tune(ref FormTuning tuning, int strength) { }

    /// <summary>The form hit a mob (the damage is already dealt).</summary>
    void OnMob(in TraitHit hit) { }

    /// <summary>The form touched a cell.</summary>
    void OnCell(in TraitTouch touch) { }

    /// <summary>The spell was delivered (once per cast, once per tick of a held form, and once per echo of either;
    /// <see cref="FormCast.Echo"/> says which), after its form ran.</summary>
    void OnCast(FormCast cast, int strength) { }

    /// <summary>The spell was cast on yourself (sneak + right-click) with this trait in its ring at
    /// <paramref name="strength"/>: its self effect on <see cref="Self.SelfCast.Target"/>, as the trait's <c>self</c>
    /// text says. Authoritative side only.</summary>
    void OnSelf(Self.SelfCast cast, int strength) { }

    /// <summary>The form arrived somewhere and ended there (a bolt's or a boulder's landing, a field's end). A held form
    /// never lands.</summary>
    void OnLand(in TraitLand land) { }
}
