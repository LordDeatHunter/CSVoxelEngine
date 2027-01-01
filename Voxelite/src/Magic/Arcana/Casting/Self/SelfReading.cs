using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Arcana;

namespace VoxelEngine.Magic.Arcana.Casting.Self;

/// <summary>
/// What a circle does cast on yourself, read from its <see cref="SpellReading"/>: the heart gives the main effect, at
/// a strength of its tier plus every active ring orb of its own aspect (doubles make it stronger), and every other
/// active ring orb adds its traits' self effects. The heart's own ring traits are what the heart's effect already is,
/// so they are not added twice: one that another orb brings (a greater orb's extra trait) strengthens the heart's
/// effect instead. Pure and deterministic, like the reading.
/// </summary>
/// <param name="HeartStrength">The heart effect's strength, at least 1.</param>
/// <param name="Traits">The ring's traits with their summed strengths, strongest first (ties by id).</param>
internal sealed record SelfReading(int HeartStrength, IReadOnlyList<TraitAmount> Traits)
{
    /// <summary>The self reading of <paramref name="reading"/>.</summary>
    public static SelfReading Of(SpellReading reading)
    {
        var heart = reading.Heart.Aspect;
        var strength = reading.Heart.Tier;
        var traits = new Dictionary<ArcanaTrait, int>();
        foreach (var orb in reading.Active)
        {
            if (orb.Aspect == heart)
            {
                strength += orb.Tier;
                continue;
            }
            foreach (var t in orb.Aspect.Ring) Add(t.Trait, t.Strength * orb.Tier);
            if (orb.IsGreater)
                foreach (var t in orb.Aspect.Greater.Adds) Add(t.Trait, t.Strength);
        }
        var list = traits.Select(p => new TraitAmount(p.Key, p.Value))
            .OrderByDescending(t => t.Strength).ThenBy(t => t.Trait.Id, StringComparer.Ordinal).ToList();
        return new SelfReading(strength, list);

        void Add(ArcanaTrait trait, int amount)
        {
            if (heart.Ring.Any(own => own.Trait == trait)) strength += amount;
            else traits[trait] = traits.GetValueOrDefault(trait) + amount;
        }
    }

    /// <summary>The strength of <paramref name="traitId"/> among the ring's traits, 0 when it has none.</summary>
    public int StrengthOf(string traitId)
    {
        foreach (var t in Traits)
            if (t.Trait.Id == traitId) return t.Strength;
        return 0;
    }
}
