using System;

namespace VoxelEngine.Magic.Arcana;

/// <summary>
/// The rule for filling an orb with gas (the orb table's job): an orb takes only gas of its own tier, only one aspect
/// (an empty orb takes any, a partly filled one only more of its own), and never more than its capacity. What it does
/// not take stays where it came from, so no gas is lost or made.
/// <code>
/// var pour = OrbFilling.Pour(stack.Get&lt;OrbFillComponent&gt;(), orbTier, gas, units);
/// pipe.Drain(pour.Taken);
/// if (pour.Full) SwapForFilledOrb(OrbItem.Filled(gas)); else stack.Set(pour.Fill);
/// </code>
/// </summary>
public static class OrbFilling
{
    /// <summary>Pours up to <paramref name="units"/> of <paramref name="gas"/> into an orb of <paramref name="orbTier"/> holding <paramref name="fill"/>.</summary>
    public static OrbPour Pour(OrbFillComponent fill, int orbTier, ArcanaOrb gas, int units)
    {
        var capacity = OrbItem.Capacity(orbTier);
        if (units <= 0 || gas.Tier != orbTier || (fill.Aspect != null && fill.Aspect != gas.Aspect) || fill.Amount >= capacity)
            return new OrbPour(fill, 0, fill.Amount >= capacity);
        var taken = Math.Min(units, capacity - fill.Amount);
        var next = new OrbFillComponent(gas.Aspect, fill.Amount + taken);
        return new OrbPour(next, taken, next.Amount >= capacity);
    }

}
