using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;

namespace VoxelEngine.Magic.Arcana.Casting;

/// <summary>
/// The traits of one spell bound to the classes that carry them out: what a form calls when it hits a mob or touches
/// a cell, and the <see cref="FormTuning"/> they shaped. Built from a <see cref="SpellReading"/>; a trait of the
/// reading that has no <see cref="ISpellTrait"/> class is left out (see <see cref="Has"/>).
/// </summary>
internal sealed class SpellTraits
{
    private static readonly Dictionary<string, ISpellTrait> ById = Build();

    private readonly List<(ISpellTrait Trait, int Strength)> _bound = [];

    private SpellTraits(FormTuning tuning) => Tuning = tuning;

    /// <summary>Whether the trait <paramref name="traitId"/> has a class that carries it out.</summary>
    public static bool Has(string traitId) => ById.ContainsKey(traitId);

    /// <summary>The class that carries out <paramref name="traitId"/>, or null when it has none.</summary>
    public static ISpellTrait? Find(string traitId) => ById.GetValueOrDefault(traitId);

    /// <summary>The ids of the traits that have a class.</summary>
    public static IEnumerable<string> Ids => ById.Keys;

    /// <summary>How the traits shaped the form's flight and hit.</summary>
    public FormTuning Tuning { get; }

    /// <summary>The status effect of the spell's strongest trait that leaves one, or null when none does: what decides
    /// whether a body proof against an effect shrugs the whole spell off (<see cref="Mob.ShrugsOff"/>).</summary>
    public string? LeadingEffect
    {
        get
        {
            foreach (var (trait, _) in _bound)
                if (trait.MobEffect is { } effect) return effect;
            return null;
        }
    }

    /// <summary>Whether a trait of the spell drenches what it hits (<see cref="ISpellTrait.Wets"/>).</summary>
    public bool Wets
    {
        get
        {
            foreach (var (trait, _) in _bound)
                if (trait.Wets) return true;
            return false;
        }
    }

    /// <summary>Whether a trait of the spell leaves the status effect <paramref name="effect"/> on a mob
    /// (<see cref="ISpellTrait.MobEffect"/>), the strongest or not.</summary>
    public bool Leaves(string effect)
    {
        foreach (var (trait, _) in _bound)
            if (trait.MobEffect == effect) return true;
        return false;
    }

    /// <summary>The traits of <paramref name="reading"/>, strongest first as the reading lists them.</summary>
    public static SpellTraits Of(SpellReading reading)
    {
        var tuning = new FormTuning();
        var bound = new List<(ISpellTrait, int)>();
        foreach (var amount in reading.Traits)
        {
            if (!ById.TryGetValue(amount.Trait.Id, out var trait)) continue;
            trait.Tune(ref tuning, amount.Strength);
            bound.Add((trait, amount.Strength));
        }
        var traits = new SpellTraits(tuning);
        traits._bound.AddRange(bound);
        return traits;
    }

    /// <summary>Every trait's effect on a mob the form hit.</summary>
    public void HitMob(FormCast cast, Mob mob, Vector3 from, Vector3 direction, float damage)
    {
        foreach (var (trait, strength) in _bound)
            trait.OnMob(new TraitHit(cast, mob, from, direction, strength, damage));
    }

    /// <summary>Every trait's effect once the spell was delivered.</summary>
    public void Cast(FormCast cast)
    {
        foreach (var (trait, strength) in _bound)
            trait.OnCast(cast, strength);
    }

    /// <summary>Every trait's effect where the form arrived and ended.</summary>
    public void Land(FormCast cast, Vector3 at, float size, bool struck, bool gathered)
    {
        foreach (var (trait, strength) in _bound)
            trait.OnLand(new TraitLand(cast, at, size, struck, gathered, strength));
    }

    /// <summary>Every trait's effect on a cell the form touched.</summary>
    public void TouchCell(FormCast cast, Vector3 cell)
    {
        foreach (var (trait, strength) in _bound)
            trait.OnCell(new TraitTouch(cast, cell, strength));
    }

    private static Dictionary<string, ISpellTrait> Build()
    {
        var traits = new Dictionary<string, ISpellTrait>(StringComparer.Ordinal);
        foreach (var trait in CastDiscovery<ISpellTrait>.Instances)
            if (!traits.TryAdd(trait.Id, trait))
                throw new InvalidOperationException(
                    $"Two spell traits claim the id '{trait.Id}': {traits[trait.Id].GetType().Name} and {trait.GetType().Name}.");
        return traits;
    }
}
