using System;
using System.Collections.Generic;
using VoxelEngine.Content.Spells;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Items;

/// <summary>
/// The rules for binding, clearing and selecting a staff's spell slots, pure and GL-free: each takes
/// the current <see cref="StaffComponent"/> and returns a new one, never changing the input. A slot
/// is bound only to a design that compiles <see cref="SpellVerdict.Valid"/> against the staff's own
/// tags, stage limit and reagent sockets, so a tier gates its parts by tag, how deep its spells nest and
/// how many reagents each stage takes. <see cref="Magic.HeldStaff"/> (the spell table and the
/// server's inventory rules) calls it; a client only predicts a binding, the server's inventory
/// snapshot is the truth.
/// </summary>
public static class StaffBinding
{
    /// <summary>
    /// Binds <paramref name="design"/> into <paramref name="slot"/>. True with the new component when
    /// the slot exists and the design compiles valid against <see cref="StaffItem.AllowedTags"/> and
    /// <see cref="StaffItem.MaxStages"/>; otherwise false with <paramref name="result"/> equal to
    /// <paramref name="current"/>. <paramref name="verdict"/> is the design's verdict either way.
    /// </summary>
    public static bool TryBind(StaffItem staff, in StaffComponent current, int slot, SpellDesign design,
        out StaffComponent result, out SpellVerdict verdict)
    {
        verdict = design.Compile(staff.AllowedTags, staff.MaxStages, staff.ReagentSockets).Verdict;
        result = current;
        if (slot < 0 || slot >= staff.Slots || verdict != SpellVerdict.Valid) return false;

        var slots = SlotsOf(staff, current);
        slots[slot] = design.Keys();
        result = new StaffComponent(slots, Math.Clamp(current.Selected, 0, staff.Slots - 1));
        return true;
    }

    /// <summary>A copy with <paramref name="slot"/> unbound; the input unchanged when the slot does not exist.</summary>
    public static StaffComponent Clear(StaffItem staff, in StaffComponent current, int slot)
    {
        if (slot < 0 || slot >= staff.Slots) return current;
        var slots = SlotsOf(staff, current);
        slots[slot] = null;
        return new StaffComponent(slots, current.Selected);
    }

    /// <summary>Moves the selected slot by <paramref name="step"/>, wrapping over the staff's slots both ways.</summary>
    public static StaffComponent Cycle(StaffItem staff, in StaffComponent current, int step)
    {
        var selected = ((current.Selected + step) % staff.Slots + staff.Slots) % staff.Slots;
        return new StaffComponent(SlotsOf(staff, current), selected);
    }

    /// <summary>Selects <paramref name="slot"/>, clamped to the staff's slots.</summary>
    public static StaffComponent Select(StaffItem staff, in StaffComponent current, int slot) =>
        new(SlotsOf(staff, current), Math.Clamp(slot, 0, staff.Slots - 1));

    // The component's slots as a list as long as the staff, for building a changed component
    private static IReadOnlyList<string>?[] SlotsOf(StaffItem staff, in StaffComponent current)
    {
        var slots = new IReadOnlyList<string>?[staff.Slots];
        for (var i = 0; i < slots.Length; i++)
            slots[i] = current.IsBound(i) ? current.PartsAt(i) : null;
        return slots;
    }
}
