using System.Collections.Generic;
using VoxelEngine.Content.Arcana;

namespace VoxelEngine.Magic.Arcana;

/// <summary>
/// What a staff holds of the new magic (its <c>staff.arcana</c>): how many spell circles, how many ring orbs each may
/// have, which aspect groups and up to which tier it channels. The wooden staff: one spell, a heart and one ring orb,
/// everyday aspects only; the crystal staff: four spells, all five places.
/// <code>
/// if (staff.Arcana is { } limits &amp;&amp; limits.Check(circle) is var verdict &amp;&amp; verdict != CircleVerdict.Ok) Show(verdict);
/// </code>
/// </summary>
/// <param name="Spells">Spell circles it holds, one per slot.</param>
/// <param name="RingPlaces">Ring orbs a circle on it may have, 0..4.</param>
/// <param name="Groups">The aspect groups it channels; a fusion passes when both its parents' groups do.</param>
/// <param name="MaxTier">1 for normal orbs only, 2 for greater ones too.</param>
public sealed record StaffArcanaLimits(int Spells, int RingPlaces, IReadOnlySet<AspectGroup> Groups, int MaxTier)
{
    /// <summary>Whether the staff channels <paramref name="aspect"/>, by group (a fusion by both parents').</summary>
    public bool Allows(ArcanaAspect aspect) => aspect.Parents is var (first, second)
        ? Allows(first) && Allows(second)
        : Groups.Contains(aspect.Group);

    /// <summary>
    /// Whether <paramref name="circle"/> fits the staff: a heart, no more ring orbs than its ring places, every orb of a
    /// group it channels and no tier above its own. The first failing check, in that order, or Ok.
    /// </summary>
    public CircleVerdict Check(SpellCircle circle)
    {
        if (circle.Heart == null) return CircleVerdict.NoHeart;
        if (circle.RingCount > RingPlaces) return CircleVerdict.RingTooLarge;
        foreach (var orb in circle.Orbs)
            if (!Allows(orb.Aspect)) return CircleVerdict.GroupNotAllowed;
        foreach (var orb in circle.Orbs)
            if (orb.Tier > MaxTier) return CircleVerdict.TierNotAllowed;
        return CircleVerdict.Ok;
    }

    /// <summary>Whether <paramref name="slot"/> is one of its spell slots.</summary>
    public bool HasSlot(int slot) => slot >= 0 && slot < Spells;
}
