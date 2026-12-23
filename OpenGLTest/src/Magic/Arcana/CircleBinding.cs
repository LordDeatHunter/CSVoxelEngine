using System.Collections.Generic;
using VoxelEngine.Items;

namespace VoxelEngine.Magic.Arcana;

/// <summary>
/// Binding a spell circle to a staff slot: the one transaction that spends orbs. Every check runs before anything
/// changes, so a refused bind changes nothing: the staff can hold circles and has the slot, the circle fits its limits
/// (<see cref="StaffArcanaLimits.Check"/>), the player knows every orb in it, holds one filled orb per placed orb and has
/// room for the empty orbs that come back (one per filled orb, of its tier). Creative binds for free. Binding over a
/// slot that already holds a circle replaces it (its orbs were spent when it was bound). Casting afterwards costs only
/// mana (blood: health), never orbs.
/// <code>
/// var verdict = CircleBinding.TryBind(staff, stack.Get&lt;StaffCirclesComponent&gt;(), slot, circle, inventory.Arcana,
///     new InventoryOrbLedger(inventory), creative, out var bound);
/// if (verdict == CircleVerdict.Ok) stack.Set(bound);
/// </code>
/// </summary>
public static class CircleBinding
{
    /// <summary>Binds <paramref name="circle"/> into <paramref name="slot"/>; the verdict says why not, and on Ok <paramref name="result"/> is the new component.</summary>
    public static CircleVerdict TryBind(StaffItem staff, StaffCirclesComponent current, int slot, SpellCircle circle,
        ArcanaStudy study, IOrbLedger ledger, bool creative, out StaffCirclesComponent result)
    {
        result = current;
        if (staff.Arcana is not { } limits) return CircleVerdict.NotAnArcanaStaff;
        if (!limits.HasSlot(slot)) return CircleVerdict.NoSuchSlot;
        var verdict = limits.Check(circle);
        if (verdict != CircleVerdict.Ok) return verdict;
        if (!creative)
        {
            if (!study.KnowsAll(circle)) return CircleVerdict.NotLearned;
            var delta = Spend(circle);
            foreach (var (orb, change) in delta)
                if (change < 0 && ledger.CountOf(orb) < -change) return CircleVerdict.MissingOrbs;
            if (!ledger.Fits(delta)) return CircleVerdict.NoRoom;
            ledger.Apply(delta);
        }
        result = current.With(slot, circle);
        return CircleVerdict.Ok;
    }

    /// <summary>What binding <paramref name="circle"/> changes in the orbs held: one filled orb taken per placed orb, one empty orb of its tier given back.</summary>
    public static Dictionary<OrbItem, int> Spend(SpellCircle circle)
    {
        var delta = new Dictionary<OrbItem, int>();
        foreach (var orb in circle.Orbs)
        {
            Change(OrbItem.Filled(orb), -1);
            Change(OrbItem.Empty(orb.Tier), +1);
        }
        return delta;

        void Change(OrbItem item, int by) => delta[item] = delta.GetValueOrDefault(item) + by;
    }
}
