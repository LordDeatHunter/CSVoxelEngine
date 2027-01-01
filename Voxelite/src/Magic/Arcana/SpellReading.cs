using System.Collections.Generic;
using VoxelEngine.Content.Arcana;

namespace VoxelEngine.Magic.Arcana;

/// <summary>
/// What a circle compiles to (<see cref="CircleCompiler.TryCompile"/>): everything a form session needs to cast it and a
/// screen needs to draw it. Immutable and deterministic: the same circle, turned or mirrored, reads the same apart from
/// <see cref="Places"/> and <see cref="Reactions"/>, which turn with it.
/// </summary>
public sealed class SpellReading
{
    internal SpellReading(SpellCircle circle, string key, ArcanaOrb heart, IReadOnlyList<PlaceState> places,
        IReadOnlyList<RingReaction> reactions, IReadOnlyList<ArcanaOrb> active, IReadOnlyList<TraitAmount> traits,
        float cost, bool paysWithHealth, float power, float reach, float size, float duration)
    {
        Circle = circle;
        Key = key;
        Heart = heart;
        Places = places;
        Reactions = reactions;
        Active = active;
        Traits = traits;
        Cost = cost;
        PaysWithHealth = paysWithHealth;
        Power = power;
        Reach = reach;
        Size = size;
        Duration = duration;
    }

    /// <summary>The circle as laid out.</summary>
    public SpellCircle Circle { get; }

    /// <summary>The spell's canonical key (<see cref="CircleKey"/>): what the discovered set and the book store.</summary>
    public string Key { get; }

    /// <summary>The heart orb.</summary>
    public ArcanaOrb Heart { get; }

    /// <summary>How the spell travels: the heart aspect's form (a fused heart's first parent's).</summary>
    public HeartForm Form => Heart.Aspect.Heart;

    /// <summary>Each ring place's state, positions 0..3.</summary>
    public IReadOnlyList<PlaceState> Places { get; }

    /// <summary>The cancels and fusions between neighbors, for a screen to draw as links.</summary>
    public IReadOnlyList<RingReaction> Reactions { get; }

    /// <summary>The ring orbs that add their traits: the active ones by position, then each fusion's result.</summary>
    public IReadOnlyList<ArcanaOrb> Active { get; }

    /// <summary>
    /// The spell's traits with their summed strengths, strongest first (ties by trait id): the heart's own and every
    /// active ring orb's, a greater orb's doubled plus what its greater version adds. What the form does on hit.
    /// </summary>
    public IReadOnlyList<TraitAmount> Traits { get; }

    /// <summary>The full cost; per second for a held form. Mana, or health when <see cref="PaysWithHealth"/>.</summary>
    public float Cost { get; }

    /// <summary>Whether it is paid with health (blood in the heart or active in the ring).</summary>
    public bool PaysWithHealth { get; }

    /// <summary>Mana a cast takes; 0 when paid with health.</summary>
    public float ManaCost => PaysWithHealth ? 0f : Cost;

    /// <summary>Health a cast takes; 0 when paid with mana.</summary>
    public float HealthCost => PaysWithHealth ? Cost * ArcanaConfig.HealthPerMana : 0f;

    /// <summary>Whether the form is held (a stream while the button is down).</summary>
    public bool Held => Form.Held;

    /// <summary>Whether holding the button charges it before release: every form that is not held.</summary>
    public bool Chargeable => !Form.Held;

    /// <summary>Damage or force.</summary>
    public float Power { get; }

    /// <summary>Reach in blocks.</summary>
    public float Reach { get; }

    /// <summary>Radius or width in blocks.</summary>
    public float Size { get; }

    /// <summary>Seconds it lasts (0 for an instant form).</summary>
    public float Duration { get; }

    /// <summary>The same spell with its price, power, reach and size multiplied: what a charge makes of it
    /// (<see cref="Casting.Charging.SpellCharge.Charged"/>). Its key, and so the spell it is, stays.</summary>
    internal SpellReading Scaled(float cost, float power, float reach, float size) =>
        new(Circle, Key, Heart, Places, Reactions, Active, Traits, Cost * cost, PaysWithHealth, Power * power,
            Reach * reach, Size * size, Duration);

    /// <summary>The strength of <paramref name="traitId"/> in the spell, 0 when it has none.</summary>
    public int StrengthOf(string traitId)
    {
        foreach (var t in Traits)
            if (t.Trait.Id == traitId) return t.Strength;
        return 0;
    }
}
