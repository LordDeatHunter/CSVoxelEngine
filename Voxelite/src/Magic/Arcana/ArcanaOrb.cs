using System;
using VoxelEngine.Content.Arcana;

namespace VoxelEngine.Magic.Arcana;

/// <summary>
/// An aspect at a tier: what one place of a <see cref="SpellCircle"/> holds (one filled orb), and what a player learns
/// (<see cref="ArcanaStudy.Knows(ArcanaOrb)"/>). Tier 1 is the normal aspect, tier 2 the greater one.
/// </summary>
public readonly record struct ArcanaOrb
{
    /// <summary>An orb of <paramref name="aspect"/> at <paramref name="tier"/> (1 or 2).</summary>
    public ArcanaOrb(ArcanaAspect aspect, int tier = 1)
    {
        if (tier is < 1 or > 2) throw new ArgumentOutOfRangeException(nameof(tier), tier, "An orb's tier is 1 or 2.");
        Aspect = aspect ?? throw new ArgumentNullException(nameof(aspect));
        Tier = tier;
    }

    /// <summary>The aspect.</summary>
    public ArcanaAspect Aspect { get; }

    /// <summary>1 for normal, 2 for greater.</summary>
    public int Tier { get; }

    /// <summary>Whether it is a greater orb.</summary>
    public bool IsGreater => Tier == 2;

    /// <summary><c>fire</c> or <c>fire+</c> (<see cref="ArcanaKeys"/>).</summary>
    public string Key => ArcanaKeys.AspectKey(Aspect, Tier);

    /// <inheritdoc/>
    public override string ToString() => Key;
}
