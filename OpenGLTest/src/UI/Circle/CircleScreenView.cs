using System.Collections.Generic;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.Circle;

/// <summary>
/// The circle screen's state, GL-free: which staff slot is shown, the circle being laid out for it (a draft: nothing
/// is spent until it is bound), the orb under the pointer and the line the screen last said. The rules of laying out
/// are here: an orb goes only into the heart or a ring place the staff has open, and only of an aspect the player has
/// learned (anything in creative); a press on BIND over a slot that already holds a spell asks once before it binds.
/// What binding costs and whether it is allowed is <see cref="HeldCircles"/>'s, on the authoritative side.
/// </summary>
public sealed class CircleScreenView
{
    private IReadOnlyList<ArcanaAspect>? _pack;

    /// <summary>Shown when the table is used without a staff in hand.</summary>
    public const string HoldStaffHint = "Hold a staff to use the spell table";

    public bool IsOpen { get; set; }

    /// <summary>Whether the player is creative (binds free, lays any aspect); the input sets it every frame.</summary>
    public bool Creative { get; set; }

    /// <summary>The slide and fade the screen opens and closes with.</summary>
    public PanelTransition Transition { get; } = new();

    /// <summary>The staff slot the circle is laid out for.</summary>
    public int Slot { get; private set; }

    /// <summary>The circle on the table.</summary>
    public SpellCircle Circle { get; private set; } = SpellCircle.Empty;

    /// <summary>Whether BIND was pressed over a used slot and the screen is waiting for the second press.</summary>
    public bool Confirming { get; private set; }

    /// <summary>What the screen last said about a press (a refusal, the question, "Bound."), or null.</summary>
    public string? Notice { get; private set; }

    /// <summary>Counts every change of the above, so a renderer can cache what it derives.</summary>
    public int Version { get; private set; }

    public PointerDrag<CircleDragItem> Drag { get; } = new();

    /// <summary>The pack's aspects in drawing order: the base ones, then the fused.</summary>
    public IReadOnlyList<ArcanaAspect> Pack => _pack ??= [.. ArcanaRegistry.Catalog.Base, .. ArcanaRegistry.Catalog.Fused];

    /// <summary>Shows <paramref name="slot"/>: the table holds what is bound there, or nothing.</summary>
    public void SelectSlot(int slot, StaffCirclesComponent circles)
    {
        Slot = slot;
        Circle = circles.CircleAt(slot) ?? SpellCircle.Empty;
        Settle(null);
        Drag.Cancel();
    }

    /// <summary>Closes the screen at once and forgets the draft (a new world).</summary>
    public void Reset()
    {
        IsOpen = false;
        Circle = SpellCircle.Empty;
        _pack = null;
        Transition.Reset();
        Settle(null);
        Drag.Cancel();
    }

    /// <summary>The orb in <paramref name="place"/> (<see cref="CirclePlaces"/>), or null.</summary>
    public ArcanaOrb? At(int place) =>
        place == CirclePlaces.Heart ? Circle.Heart : place >= 0 && place < Circle.Ring.Count ? Circle.Ring[place] : null;

    /// <summary>Whether the staff of <paramref name="limits"/> has <paramref name="place"/> open: the heart always,
    /// a ring place within its count.</summary>
    public static bool IsOpenPlace(int place, StaffArcanaLimits? limits) =>
        limits != null && (place == CirclePlaces.Heart || (place >= 0 && place < limits.RingPlaces));

    /// <summary>
    /// Lays <paramref name="orb"/> into <paramref name="place"/>, over whatever was there. False, with the notice
    /// saying why, for a closed place and for an aspect the player has not learned.
    /// </summary>
    public bool Put(ArcanaOrb orb, int place, StaffArcanaLimits? limits, ArcanaStudy study, bool creative)
    {
        if (!IsOpenPlace(place, limits))
        {
            Settle(limits == null
                ? SpellText.Verdict(CircleVerdict.NotAnArcanaStaff)
                : "That place is closed: this staff's ring holds " + Places(limits.RingPlaces) + ".");
            return false;
        }
        if (!creative && !study.Knows(orb))
        {
            Settle("You have not learned " + orb.Aspect.Name + " yet.");
            return false;
        }
        Circle = place == CirclePlaces.Heart ? Circle.WithHeart(orb) : Circle.With(place, orb);
        Settle(null);
        return true;
    }

    /// <summary>Lays <paramref name="orb"/> into the first free open place: the heart, then the ring from the top
    /// round. False when every open place is taken, or for what <see cref="Put"/> refuses.</summary>
    public bool PutFirstFree(ArcanaOrb orb, StaffArcanaLimits? limits, ArcanaStudy study, bool creative)
    {
        for (var place = CirclePlaces.Heart; place < Circle.Ring.Count; place++)
            if (At(place) == null && IsOpenPlace(place, limits))
                return Put(orb, place, limits, study, creative);
        Settle(limits == null ? SpellText.Verdict(CircleVerdict.NotAnArcanaStaff) : "Every open place holds an orb. Click one to take it back.");
        return false;
    }

    /// <summary>Takes the orb out of <paramref name="place"/>, back to the pack.</summary>
    public void Take(int place)
    {
        if (At(place) == null) return;
        Circle = place == CirclePlaces.Heart ? Circle.WithHeart(null) : Circle.With(place, null);
        Settle(null);
    }

    /// <summary>Moves the orb in <paramref name="from"/> to <paramref name="to"/>; what was there goes the other way.
    /// False for a closed target.</summary>
    public bool Move(int from, int to, StaffArcanaLimits? limits)
    {
        if (from == to || At(from) is not { } moved) return false;
        if (!IsOpenPlace(to, limits))
        {
            Settle("That place is closed on this staff.");
            return false;
        }
        var other = At(to);
        var circle = to == CirclePlaces.Heart ? Circle.WithHeart(moved) : Circle.With(to, moved);
        Circle = from == CirclePlaces.Heart ? circle.WithHeart(other) : circle.With(from, other);
        Settle(null);
        return true;
    }

    /// <summary>
    /// A press on BIND, given what binding would answer (<see cref="HeldCircles.Judge"/>) and whether the slot already
    /// holds a spell: a refusal says why, a used slot is asked about once, and otherwise (or on the press after the
    /// question) the circle is to be bound.
    /// </summary>
    public CircleBindStep PressBind(CircleVerdict verdict, bool slotUsed)
    {
        if (verdict != CircleVerdict.Ok)
        {
            Settle(SpellText.Verdict(verdict));
            return CircleBindStep.Refused;
        }
        if (slotUsed && !Confirming)
        {
            Settle("This slot already holds a spell. Press BIND again to write over it.");
            Confirming = true;
            return CircleBindStep.Asked;
        }
        Settle(null);
        return CircleBindStep.Bind;
    }

    /// <summary>Shows <paramref name="notice"/> (a bind that went through, a clear).</summary>
    public void Say(string notice) => Settle(notice);

    // Every change drops a pending question
    private void Settle(string? notice)
    {
        Notice = notice;
        Confirming = false;
        Version++;
    }

    private static string Places(int count) => count == 1 ? "one orb" : count + " orbs";
}
